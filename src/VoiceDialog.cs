using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace AudioHub
{
    internal sealed class VoiceDialog
    {
        private enum State { Idle, Starting, Recording, Stopping, Ready, Playing, Sending }
        private State state;
        private readonly Phone phone;
        private readonly Endpoint mic;
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        private readonly Stopwatch elapsed = new Stopwatch();
        private readonly Button main, save, discard, send;
        private readonly TextBlock hint, duration, stage;
        private VoiceRecorder recorder;
        private byte[] audio;
        private MediaPlayer player;
        private MediaSource media;
        private Windows.Storage.Streams.IRandomAccessStream playback;
        private CancellationTokenSource transfer;
        private bool closed, saved;
        public Window View { get; }
        private T Find<T>(string name) where T : class => (T)View.FindName(name);

        public VoiceDialog(Window owner, Endpoint mic, Phone phone)
        {
            View = Tools.Dialog(owner, "Voice.xaml");
            this.mic = mic;
            this.phone = phone;
            main = Find<Button>("MainAction");
            save = Find<Button>("Save");
            discard = Find<Button>("Discard");
            send = Find<Button>("Send");
            hint = Find<TextBlock>("Hint");
            duration = Find<TextBlock>("Duration");
            stage = Find<TextBlock>("Stage");
            Find<TextBlock>("Input").Text = mic?.Name ?? Ui.NoMic;
            Find<TextBlock>("Destination").Text = phone?.Name ?? Ui.ChoosePhoneBeforeRecord;
            main.Click += async (s, e) =>
            {
                if (state == State.Idle) await Start();
                else if (state == State.Recording) await Stop();
                else if (state == State.Ready) Listen();
                else if (state == State.Playing) StopListening();
            };
            timer.Tick += async (s, e) =>
            {
                duration.Text = elapsed.Elapsed.ToString(@"mm\:ss");
                if (state == State.Recording && elapsed.Elapsed.TotalMinutes >= 10) await Stop();
            };
            save.Click += (s, e) => Save();
            discard.Click += (s, e) => { ClearAudio(); ShowState(State.Idle); };
            send.Click += async (s, e) => await Send();
            View.Closing += Closing;
            View.Closed += (s, e) =>
            {
                closed = true;
                timer.Stop();
                transfer?.Cancel();
                recorder?.Dispose();
                ReleasePlayer();
                ClearAudio();
            };
            ShowState(State.Idle);
        }

        private void Closing(object sender, CancelEventArgs e)
        {
            if (state == State.Stopping || state == State.Starting) { e.Cancel = true; return; }
            if (state == State.Sending)
            {
                transfer?.Cancel();
                e.Cancel = true;
                return;
            }
            if (state == State.Recording || (audio != null && !saved))
                e.Cancel = MessageBox.Show(View, Ui.DiscardQuestion, "AudioHub",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes;
        }

        private void ShowState(State next, string text = null)
        {
            state = next;
            bool ready = next == State.Ready;
            bool sending = next == State.Sending;
            Find<Grid>("Review").Visibility = audio == null ? Visibility.Collapsed : Visibility.Visible;
            save.IsEnabled = discard.IsEnabled = ready;
            main.IsEnabled = ready || next == State.Playing || next == State.Recording || (next == State.Idle && mic != null);
            main.Background = Hub.Color(next == State.Recording ? "#B12B48" : "#5145CF");
            send.IsEnabled = (ready && phone?.Container != null && phone.Container != Guid.Empty) || sending;
            send.Content = sending ? Ui.CancelTransfer : Ui.SendToPhone;
            stage.Foreground = Hub.Color(next == State.Recording ? "#AD2345" : "#192237");
            switch (next)
            {
                case State.Idle:
                    stage.Text = Ui.ReadyToRecord; main.Content = Ui.StartRecording;
                    duration.Text = "00:00";
                    break;
                case State.Starting:
                    stage.Text = Ui.OpeningMic; main.Content = Ui.Wait; break;
                case State.Recording:
                    stage.Text = Ui.Recording; main.Content = Ui.StopRecording; break;
                case State.Stopping:
                    stage.Text = Ui.Preparing; main.Content = Ui.Wait; break;
                case State.Playing:
                    stage.Text = Ui.Playing; main.Content = Ui.StopPlayback; break;
                default:
                    stage.Text = sending ? Ui.Transferring : Ui.RecordingReady;
                    main.Content = Ui.PlayRecording; break;
            }
            hint.Text = text ?? (audio == null
                ? Ui.RecordingHint
                : !send.IsEnabled ? Ui.LocalSaveHint
                : Ui.ShareHint);
        }

        private async Task Start()
        {
            ShowState(State.Starting);
            var session = recorder = new VoiceRecorder();
            session.Failed += () => View.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!closed && session == recorder && (state == State.Starting || state == State.Recording))
                    Failed(Ui.MicInterrupted);
            }));
            try
            {
                using (var level = new Volume(mic.Id))
                    if (level.Muted || level.Percent == 0)
                        throw new InvalidOperationException(Ui.MicMuted);
                await session.StartAsync(mic);
                if (recorder != session || closed) { session.Dispose(); return; }
                elapsed.Restart();
                timer.Start();
                ShowState(State.Recording);
            }
            catch (UnauthorizedAccessException) { Failed(Ui.MicPermission); }
            catch (InvalidOperationException ex) { Failed(ex.Message); }
            catch (Exception ex) { Failed(string.Format(Ui.MicFailure, ex.HResult)); }
        }

        private async Task Stop()
        {
            ShowState(State.Stopping);
            elapsed.Stop();
            timer.Stop();
            duration.Text = elapsed.Elapsed.ToString(@"mm\:ss");
            try
            {
                var recording = await recorder.StopAsync();
                recorder = null;
                Review(recording, elapsed.Elapsed);
            }
            catch (Exception) { Failed(Ui.AudioFailure); }
        }

        internal void Review(byte[] recording, TimeSpan length)
        {
            audio = recording;
            duration.Text = length.ToString(@"mm\:ss");
            ShowState(State.Ready);
        }

        private void Failed(string message)
        {
            timer.Stop();
            var session = recorder;
            recorder = null;
            session?.Dispose();
            ShowState(State.Idle, message);
        }

        private void Listen()
        {
            try
            {
                playback = new MemoryStream(audio, false).AsRandomAccessStream();
                media = MediaSource.CreateFromStream(playback, "audio/mp4");
                player = new MediaPlayer { AutoPlay = false };
                player.CommandManager.IsEnabled = false;
                player.MediaEnded += (p, _) => Finished(p, null);
                player.MediaFailed += (p, _) => Finished(p, Ui.PlaybackFailed);
                player.Source = media;
                ShowState(State.Playing);
                player.Play();
            }
            catch (Exception) { StopListening(Ui.CanSave); }
        }

        private void Finished(MediaPlayer source, string message)
        {
            View.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!closed && player == source) StopListening(message);
            }));
        }

        private void ReleasePlayer()
        {
            player?.Dispose(); player = null;
            media?.Dispose(); media = null;
            playback?.Dispose(); playback = null;
        }

        private void StopListening(string message = null)
        {
            ReleasePlayer();
            ShowState(State.Ready, message);
        }

        private void Save()
        {
            var dialog = new SaveFileDialog
            {
                FileName = "AudioHub-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
                DefaultExt = ".m4a", Filter = Ui.M4aFilter + "|*.m4a"
            };
            if (dialog.ShowDialog(View) != true) return;
            try
            {
                File.WriteAllBytes(dialog.FileName, audio);
                saved = true;
                hint.Text = Ui.Saved;
            }
            catch (Exception) { hint.Text = Ui.SaveFailed; }
        }

        private async Task Send()
        {
            if (transfer != null) { transfer.Cancel(); return; }
            if (phone == null || audio == null || state != State.Ready) return;
            if (MessageBox.Show(View, Ui.SendQuestion + phone.Name + "?",
                Ui.ConfirmTransfer, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                != MessageBoxResult.Yes) return;
            ShowState(State.Sending, Ui.AcceptTransfer);
            using (var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3)))
            {
                transfer = cts;
                var progress = new Progress<int>(value =>
                {
                    if (transfer == cts) stage.Text = Ui.Sending + value + "%";
                });
                try
                {
                    await BluetoothShare.TransferAsync(phone, audio, progress, cts.Token);
                    saved = true;
                    ShowState(State.Ready, Ui.TransferAccepted);
                }
                catch (OperationCanceledException) { ShowState(State.Ready, Ui.TransferCanceled); }
                catch (InvalidOperationException ex) { ShowState(State.Ready, ex.Message); }
                catch (Exception ex) { ShowState(State.Ready, string.Format(Ui.TransferFailed, ex.HResult)); }
                finally { transfer = null; }
            }
        }

        private void ClearAudio()
        {
            if (audio != null) Array.Clear(audio, 0, audio.Length);
            audio = null;
            saved = false;
        }
    }
}
