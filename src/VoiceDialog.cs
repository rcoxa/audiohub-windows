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
            Find<TextBlock>("Input").Text = mic?.Name ?? "No microphone available";
            Find<TextBlock>("Destination").Text = phone?.Name ?? "Select a phone in the main window.";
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
                e.Cancel = MessageBox.Show(View, "Close and discard this recording?", "AudioHub",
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
            send.Content = sending ? "Cancel transfer" : "Send to phone";
            stage.Foreground = Hub.Color(next == State.Recording ? "#AD2345" : "#192237");
            switch (next)
            {
                case State.Idle:
                    stage.Text = "Ready to record"; main.Content = "Start recording";
                    duration.Text = "00:00";
                    break;
                case State.Starting:
                    stage.Text = "Opening microphone…"; main.Content = "Please wait…"; break;
                case State.Recording:
                    stage.Text = "●  Recording"; main.Content = "Stop recording"; break;
                case State.Stopping:
                    stage.Text = "Preparing audio…"; main.Content = "Please wait…"; break;
                case State.Playing:
                    stage.Text = "Playing"; main.Content = "Stop playback"; break;
                default:
                    stage.Text = sending ? "Sending over Bluetooth" : "Recording ready";
                    main.Content = "Play recording"; break;
            }
            hint.Text = text ?? (audio == null
                ? "Record up to 10 minutes. Save the clip on this PC or send it to your phone over Bluetooth."
                : !send.IsEnabled ? "You can save this clip on your PC. To transfer a clip, select a compatible phone before recording."
                : "Accept the M4A file on Android, then choose Share → WhatsApp to send it to a chat.");
        }

        private async Task Start()
        {
            ShowState(State.Starting);
            var session = recorder = new VoiceRecorder();
            session.Failed += () => View.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!closed && session == recorder && (state == State.Starting || state == State.Recording))
                    Failed("Recording stopped unexpectedly. Check your microphone and try again.");
            }));
            try
            {
                using (var level = new Volume(mic.Id))
                    if (level.Muted || level.Percent == 0)
                        throw new InvalidOperationException("Your microphone is muted or set to zero. Check Windows Sound settings.");
                await session.StartAsync(mic);
                if (recorder != session || closed) { session.Dispose(); return; }
                elapsed.Restart();
                timer.Start();
                ShowState(State.Recording);
            }
            catch (UnauthorizedAccessException) { Failed("Allow desktop apps to access the microphone in Windows privacy settings."); }
            catch (InvalidOperationException ex) { Failed(ex.Message); }
            catch (Exception ex) { Failed($"Could not open the microphone ({ex.HResult:X8})."); }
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
            catch (Exception) { Failed("Could not finish recording. Check your microphone."); }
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
                player.MediaFailed += (p, _) => Finished(p, "Playback failed. Check the output device.");
                player.Source = media;
                ShowState(State.Playing);
                player.Play();
            }
            catch (Exception) { StopListening("Could not play this recording. You can still save it."); }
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
                DefaultExt = ".m4a", Filter = "M4A audio|*.m4a"
            };
            if (dialog.ShowDialog(View) != true) return;
            try
            {
                File.WriteAllBytes(dialog.FileName, audio);
                saved = true;
                hint.Text = "Recording saved on this PC.";
            }
            catch (Exception) { hint.Text = "Could not save the file. Choose another location."; }
        }

        private async Task Send()
        {
            if (transfer != null) { transfer.Cancel(); return; }
            if (phone == null || audio == null || state != State.Ready) return;
            if (MessageBox.Show(View, "Send this recording over Bluetooth to " + phone.Name + "?",
                "Confirm transfer", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                != MessageBoxResult.Yes) return;
            ShowState(State.Sending, "Accept the Bluetooth transfer on your phone.");
            using (var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3)))
            {
                transfer = cts;
                var progress = new Progress<int>(value =>
                {
                    if (transfer == cts) stage.Text = "Sending • " + value + "%";
                });
                try
                {
                    await BluetoothShare.TransferAsync(phone, audio, progress, cts.Token);
                    saved = true;
                    ShowState(State.Ready, "Your phone accepted the file. Open it on Android and choose Share → WhatsApp.");
                }
                catch (OperationCanceledException) { ShowState(State.Ready, "Transfer canceled or timed out."); }
                catch (InvalidOperationException ex) { ShowState(State.Ready, ex.Message); }
                catch (Exception ex) { ShowState(State.Ready, $"Transfer unconfirmed ({ex.HResult:X8}). Try again or save the file."); }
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
