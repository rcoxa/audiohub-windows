using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AudioHub
{
    internal interface IPlayback : IDisposable
    {
        bool Opened { get; }
        event Action Lost;
        Task ConnectAsync(Phone phone, CancellationToken cancel);
    }

    internal sealed class LinkFailure : Exception
    {
        public Func<string> Explain { get; }
        public bool Retry { get; }
        public LinkFailure(Func<string> explain, bool retry = true) { Explain = explain; Retry = retry; }
    }

    // A canceled WinRT operation may still be waiting for the Bluetooth driver.
    // Release our wait promptly and observe any late fault without updating the UI.
    internal static class Bounded
    {
        internal static async Task Wait(Task operation, CancellationToken token)
        {
            var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(() => canceled.TrySetResult(true)))
            {
                if (await Task.WhenAny(operation, canceled.Task) != operation)
                {
                    _ = operation.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    throw new OperationCanceledException(token);
                }
                await operation;
                token.ThrowIfCancellationRequested();
            }
        }

        internal static async Task<T> Wait<T>(Task<T> operation, CancellationToken token)
        {
            await Wait((Task)operation, token);
            return await operation;
        }
    }

    internal enum Phase { Idle, Opening, Live, Waiting, Repairing }

    // All state transitions run on the UI thread. A retry belongs to a specific
    // phone, never to whichever paired device happens to appear first.
    internal sealed class Connection : IDisposable
    {
        private readonly IPlayback playback;
        private readonly Func<CancellationToken, Task<Phone[]>> discover;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly Func<long> now;
        private readonly int[] seconds = { 2, 5, 10, 20, 30, 60 };
        private CancellationTokenSource pending;
        private long due;
        private int retries;
        private bool recovering, disposed, confirming;
        private Func<string> reason;

        public event Action Changed;
        public Phase State { get; private set; }
        public Phone Target { get; private set; }
        public bool AutoRetry { get; private set; } = true;
        public bool Live => State == Phase.Live && playback.Opened;
        public bool Recovering => recovering && State != Phase.Live;
        public bool CanRepair => !disposed && !confirming && Target != null &&
            (State == Phase.Live || State == Phase.Waiting || (State == Phase.Idle && reason != null));
        public string Error => reason?.Invoke();
        public int Remaining => Math.Max(0, (int)Math.Ceiling((due - now()) / 1000.0));

        public Connection(IPlayback playback, Func<CancellationToken, Task<Phone[]>> discover, Func<long> now = null)
        {
            this.playback = playback;
            this.discover = discover;
            this.now = now ?? (() => clock.ElapsedMilliseconds);
            playback.Lost += OnLost;
        }

        public void SetAutoRetry(bool enabled)
        {
            AutoRetry = enabled;
            if (!enabled && (Recovering || State == Phase.Waiting)) Stop();
        }

        internal static Phone Match(Phone target, Phone[] available)
        {
            bool known = target.Container.HasValue && target.Container != Guid.Empty;
            var exact = available.FirstOrDefault(p => string.Equals(p.Id, target.Id, StringComparison.OrdinalIgnoreCase)
                && (!known || !p.Container.HasValue || p.Container == target.Container));
            if (exact != null || !known) return exact;
            var matches = available.Where(p => p.Container == target.Container).Take(2).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        public Task StartAsync(Phone phone)
        {
            if (disposed || State != Phase.Idle || phone == null) return Task.CompletedTask;
            Target = phone;
            retries = 0;
            recovering = false;
            return AttemptAsync();
        }

        public Task RetryNowAsync()
        {
            // Windows can report Opened even after the remote audio path has stalled.
            if (State == Phase.Live)
            {
                State = Phase.Waiting;
                playback.Dispose();
                recovering = AutoRetry;
                return AttemptAsync(true);
            }
            return State == Phase.Waiting ? AttemptAsync() : Task.CompletedTask;
        }

        public Task PollAsync()
        {
            if (confirming) return Task.CompletedTask;
            if (State == Phase.Live && !playback.Opened) OnLost();
            if (State == Phase.Waiting && Remaining == 0) return AttemptAsync();
            return Task.CompletedTask;
        }

        // The repair is always interactive. Never invoke it from the retry timer.
        public async Task RepairAsync(Func<bool> confirm, Func<Task<RepairResult>> restart)
        {
            if (!CanRepair) return;
            var phone = Target;
            confirming = true;
            try { if (!confirm()) return; }
            finally { confirming = false; }
            if (!CanRepair || Target != phone) return;

            bool wasLive = Live;
            State = Phase.Repairing;
            reason = null;
            recovering = false;
            Changed?.Invoke();
            RepairResult result;
            try { result = await restart(); }
            catch (Exception) { result = RepairResult.Failed; }
            if (disposed || State != Phase.Repairing || Target != phone) return;

            if (result != RepairResult.Success)
            {
                State = wasLive && playback.Opened ? Phase.Live : Phase.Idle;
                reason = () => result == RepairResult.Canceled ? Ui.RepairCanceled : Ui.RepairFailed;
                if (State == Phase.Idle) playback.Dispose();
                Changed?.Invoke();
                return;
            }

            playback.Dispose();
            retries = 0;
            await AttemptAsync(true);
        }

        private async Task AttemptAsync(bool reopening = false)
        {
            var job = pending = new CancellationTokenSource();
            State = Phase.Opening;
            reason = null;
            Changed?.Invoke();
            try
            {
                // Allow Windows to release the old A2DP stream before creating
                // a fresh connection. The user can still cancel this delay.
                if (reopening) await Task.Delay(2000, job.Token);
                var phones = await discover(job.Token);
                if (pending != job) return;
                var fresh = Match(Target, phones);
                if (fresh == null) throw new LinkFailure(() => Ui.MissingSource);
                Target = fresh;
                await playback.ConnectAsync(fresh, job.Token);
                if (pending != job) return;
                if (!playback.Opened) throw new LinkFailure(() => Ui.PhoneClosed);
                State = Phase.Live;
                recovering = false;
                retries = 0;
            }
            catch (Exception ex)
            {
                if (pending != job) return;
                var fault = ex as LinkFailure;
                if (fault != null) reason = fault.Explain;
                else if (ex is OperationCanceledException || ex is TimeoutException) reason = () => Ui.ConnectionTimeout;
                else if (ex is UnauthorizedAccessException) reason = () => Ui.Denied;
                else if (ex.HResult == unchecked((int)0x80070016)) reason = () => Ui.ReceiverUnavailable;
                else
                {
                    var code = ex.HResult.ToString("X8");
                    reason = () => string.Format(Ui.UnknownConnection, code);
                }
                // One fresh retry on a manual failure. After an established link
                // drops, keep trying with a capped delay until explicitly stopped.
                bool retry = AutoRetry && (recovering || retries == 0) &&
                    !(ex is UnauthorizedAccessException) && (fault == null || fault.Retry);
                if (retry) Schedule();
                else { State = Phase.Idle; recovering = false; }
                playback.Dispose();
            }
            finally
            {
                job.Dispose();
                if (pending == job)
                {
                    pending = null;
                    Changed?.Invoke();
                }
            }
        }

        private void Schedule()
        {
            due = now() + seconds[retries] * 1000;
            retries = Math.Min(retries + 1, seconds.Length - 1);
            State = Phase.Waiting;
        }

        private void OnLost()
        {
            if (disposed || State != Phase.Live) return;
            reason = () => Ui.ConnectionDropped;
            recovering = AutoRetry;
            if (AutoRetry) Schedule(); else State = Phase.Idle;
            playback.Dispose();
            Changed?.Invoke();
        }

        public void Stop()
        {
            var job = pending;
            pending = null;
            State = Phase.Idle;
            recovering = false;
            reason = null;
            Target = null;
            job?.Cancel();
            playback.Dispose();
            if (!disposed) Changed?.Invoke();
        }

        public void Dispose()
        {
            disposed = true;
            playback.Lost -= OnLost;
            Stop();
        }
    }
}
