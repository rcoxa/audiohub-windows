using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Media.Audio;

namespace AudioHub
{
    internal sealed class Phone
    {
        public string Id { get; }
        public string Name { get; }
        public Guid? Container { get; }
        public Phone(string id, string name, Guid? container) { Id = id; Name = name; Container = container; }
        public override string ToString() => Name;
    }

    // Owned by the UI thread. A late completion must never revive a closed connection.
    internal sealed class Receiver : IPlayback
    {
        private AudioPlaybackConnection link;
        private CancellationTokenSource attempt;
        private SynchronizationContext owner;
        public event Action Lost;

        public static async Task<Phone[]> FindAsync(CancellationToken cancel = default)
        {
            var selector = AudioPlaybackConnection.GetDeviceSelector();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(8));
                var devices = await Bounded.Wait(DeviceInformation.FindAllAsync(selector,
                    new[] { "System.Devices.ContainerId" }).AsTask(timeout.Token), timeout.Token);
                return devices.Where(d => d.IsEnabled).Select(d => new Phone(d.Id, d.Name,
                    d.Properties.TryGetValue("System.Devices.ContainerId", out var id) ? id as Guid? : null))
                    .OrderBy(p => p.Name).ThenBy(p => p.Id).ToArray();
            }
        }

        public bool Opened
        {
            get
            {
                try { return link != null && link.State == AudioPlaybackConnectionState.Opened; }
                catch (Exception) { return false; }
            }
        }

        public async Task ConnectAsync(Phone phone, CancellationToken cancel)
        {
            Dispose();
            owner = SynchronizationContext.Current;
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(18));
                attempt = cts;
                try
                {
                    var current = AudioPlaybackConnection.TryCreateFromId(phone.Id);
                    if (current == null)
                        throw new LinkFailure(() => Ui.CheckPairing);
                    link = current;
                    if (owner != null) current.StateChanged += OnStateChanged;
                    await Bounded.Wait(current.StartAsync().AsTask(cts.Token), cts.Token);
                    cts.Token.ThrowIfCancellationRequested();
                    var result = await Bounded.Wait(current.OpenAsync().AsTask(cts.Token), cts.Token);
                    cts.Token.ThrowIfCancellationRequested();
                    switch (result.Status)
                    {
                        case AudioPlaybackConnectionOpenResultStatus.Success:
                            // Some drivers report success just before publishing the Opened state.
                            for (int i = 0; i < 8 && !Opened; i++) await Task.Delay(100, cts.Token);
                            cts.Token.ThrowIfCancellationRequested();
                            if (Opened) return;
                            throw new LinkFailure(() => Ui.PhoneClosed);
                        case AudioPlaybackConnectionOpenResultStatus.DeniedBySystem:
                            throw new LinkFailure(() => Ui.Denied, false);
                        case AudioPlaybackConnectionOpenResultStatus.RequestTimedOut:
                            throw new TimeoutException();
                        default:
                            if (result.ExtendedError?.HResult == unchecked((int)0x80070016))
                                throw new LinkFailure(() => Ui.ReceiverUnavailable);
                            var code = result.ExtendedError?.HResult.ToString("X8") ?? "A2DP";
                            throw new LinkFailure(() => string.Format(Ui.UnknownConnection, code));
                    }
                }
                catch
                {
                    if (attempt == cts) Dispose();
                    throw;
                }
                finally
                {
                    if (attempt == cts) attempt = null;
                }
            }
        }

        private void OnStateChanged(AudioPlaybackConnection sender, object args)
        {
            owner?.Post(_ =>
            {
                if (sender == link && attempt == null && !Opened)
                {
                    Dispose();
                    Lost?.Invoke();
                }
            }, null);
        }

        public void Dispose()
        {
            var inProgress = attempt;
            attempt = null;
            var old = link;
            link = null;
            inProgress?.Cancel();
            if (old == null) return;
            try { if (owner != null) old.StateChanged -= OnStateChanged; }
            catch (Exception) { /* Windows may already have invalidated the device. */ }
            try { old.Dispose(); }
            catch (Exception) { /* The Bluetooth service may have stopped. */ }
        }
    }
}
