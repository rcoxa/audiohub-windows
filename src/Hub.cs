using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace AudioHub
{
    internal sealed class Hub : IDisposable
    {
        private enum Phase { Idle, Opening, Live }
        private Phase phase;
        private readonly Receiver receiver = new Receiver();
        private readonly SoundPanel audio;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly Button source, refresh, connect;
        private readonly TextBlock phoneName, message;
        private Phone[] phones = Array.Empty<Phone>();
        private Phone selected;
        private bool scanning, closing;
        private int generation, poll;
        private Forms.NotifyIcon tray;
        private Forms.ToolStripMenuItem toggle;
        private System.Drawing.Icon icon;
        public Window View { get; }
        public bool Live => phase == Phase.Live && receiver.Opened;
        private T Find<T>(string name) where T : class => (T)View.FindName(name);

        private static readonly Dictionary<string, Brush> palette = new Dictionary<string, Brush>();
        public static Brush Color(string hex)
        {
            if (palette.TryGetValue(hex, out Brush brush)) return brush;
            brush = (Brush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return palette[hex] = brush;
        }

        public Hub()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                View = (Window)XamlReader.Load(stream);
            View.MaxHeight = SystemParameters.WorkArea.Height;
            source = Find<Button>("Source");
            refresh = Find<Button>("Refresh");
            connect = Find<Button>("Connect");
            phoneName = Find<TextBlock>("PhoneName");
            message = Find<TextBlock>("Message");
            audio = new SoundPanel(View);
            source.Click += (s, e) => ChooseSource();
            connect.Click += async (s, e) => await ToggleAsync();
            refresh.Click += async (s, e) => await ScanAsync();
            Find<Button>("SoundSettings").Click += (s, e) => Settings("sound");
            Find<Button>("BluetoothSettings").Click += (s, e) => Settings("bluetooth");
            Find<Button>("Mixer").Click += (s, e) => Settings("apps-volume");
            Find<Button>("Record").Click += (s, e) =>
            {
                audio.Refresh();
                if (audio.CurrentMic == null) { Update("Choose a microphone in Windows Sound settings."); return; }
                new VoiceDialog(View, audio.CurrentMic, selected).View.ShowDialog();
            };
            Find<Button>("WhatsApp").Click += (s, e) =>
                Tools.OpenWeb(View, "https://web.whatsapp.com/");
            Find<Button>("Calls").Click += (s, e) =>
            {
                audio.Refresh();
                Tools.Calls(View, audio.CurrentOutput, audio.CurrentMic).ShowDialog();
                audio.Refresh();
            };
            Find<Button>("Hide").Click += (s, e) => View.WindowState = WindowState.Minimized;
            receiver.Lost += Disconnected;
            View.StateChanged += (s, e) =>
            {
                if (View.WindowState == WindowState.Minimized && tray != null) View.Hide();
            };
            View.IsVisibleChanged += (s, e) => audio.SetVisible(View.IsVisible && !closing);
            View.Closed += (s, e) => Dispose();
            timer.Interval = TimeSpan.FromSeconds(2);
            timer.Tick += async (s, e) =>
            {
                if (phase == Phase.Live && !receiver.Opened) Disconnected();
                if (!View.IsVisible) return;
                audio.Refresh();
                if (selected == null && ++poll % 5 == 0) await ScanAsync();
            };
            Update();
        }

        public void Run(bool autoConnect, bool minimize)
        {
            View.Loaded += async (s, e) =>
            {
                SetupTray();
                timer.Start();
                await ScanAsync();
                if (autoConnect && phones.Length == 1 && !closing)
                {
                    try
                    {
                        if (Outputs.List().Any(o => o.IsDefault)) await ToggleAsync();
                    }
                    catch (Exception) { Update("Check your output and select Connect phone."); }
                }
                if (minimize && !closing && (!autoConnect || Live)) View.WindowState = WindowState.Minimized;
            };
            Application.Current.Run(View);
        }

        public async Task ScanAsync()
        {
            if (scanning || phase != Phase.Idle || closing) return;
            scanning = true;
            audio.Refresh();
            Update();
            string error = null;
            try
            {
                var found = await Receiver.FindAsync();
                phones = found;
                selected = found.FirstOrDefault(p => p.Id == selected?.Id) ?? found.FirstOrDefault();
            }
            catch (Exception)
            {
                selected = null;
                phones = Array.Empty<Phone>();
                error = "Check Bluetooth on this PC and refresh the list.";
            }
            finally
            {
                scanning = false;
                if (!closing) Update(error);
            }
        }

        private void ChooseSource()
        {
            if (phase != Phase.Idle || scanning) return;
            var menu = new ContextMenu { PlacementTarget = source, Placement = PlacementMode.Bottom };
            foreach (var phone in phones)
            {
                var item = new MenuItem { Header = phone.Name, IsChecked = phone == selected };
                item.Click += (s, e) => { selected = phone; Update(); };
                menu.Items.Add(item);
            }
            if (phones.Length != 0) menu.Items.Add(new Separator());
            var add = new MenuItem { Header = "Pair another phone…" };
            add.Click += (s, e) => Settings("bluetooth");
            menu.Items.Add(add);
            menu.IsOpen = true;
        }

        public async Task ToggleAsync()
        {
            if (closing || scanning) return;
            int turn = ++generation;
            if (phase != Phase.Idle)
            {
                phase = Phase.Idle;
                receiver.Dispose();
                Update();
                return;
            }
            if (selected == null) { Settings("bluetooth"); return; }
            phase = Phase.Opening;
            Update();
            string error = null;
            try { await receiver.ConnectAsync(selected); }
            catch (Exception ex) when (ex is TimeoutException || ex is OperationCanceledException)
            { error = "The phone did not respond. Check Bluetooth and try again."; }
            catch (InvalidOperationException ex) { error = ex.Message; }
            catch (Exception ex) { error = $"Connection failed ({ex.HResult:X8}). Check Bluetooth."; }
            if (closing || generation != turn) return;
            phase = receiver.Opened ? Phase.Live : Phase.Idle;
            Update(error);
        }

        private void Disconnected()
        {
            if (closing || phase != Phase.Live) return;
            receiver.Dispose();
            phase = Phase.Idle;
            Update("Connection lost. Select Connect phone to try again.");
        }

        private void Update(string error = null)
        {
            bool live = phase == Phase.Live;
            bool busy = phase == Phase.Opening;
            bool missing = selected == null;
            string state = live ? "Connected" : busy ? "Connecting" : scanning ? "Searching" : "Disconnected";
            View.Title = "AudioHub — " + state;
            string label = live ? "Disconnect phone" : busy ? "Cancel" :
                           missing && !scanning ? "Pair phone" : "Connect phone";
            phoneName.Text = scanning ? "Searching…" : selected?.Name ?? "No phones found";
            source.ToolTip = live || busy ? phoneName.Text : "Choose a paired phone";
            source.IsHitTestVisible = source.Focusable = !scanning && !live && !busy;
            Find<TextBlock>("Chevron").Visibility = source.Focusable ? Visibility.Visible : Visibility.Collapsed;
            refresh.IsEnabled = !scanning && !live && !busy;
            refresh.Visibility = live || busy ? Visibility.Collapsed : Visibility.Visible;
            connect.IsEnabled = !scanning;
            connect.Foreground = live || busy ? Color("#4538BA") : Brushes.White;
            connect.Background = live || busy ? Color("#EEECFF") : Color("#5145CF");
            Find<TextBlock>("ConnectLabel").Text = label;
            Find<TextBlock>("ConnectGlyph").Text = live ? "\uE7E8" : busy ? "\uE711" : "\uE702";
            Find<Border>("Pill").Background = Color(live ? "#D9F5EB" : busy ? "#FFF0CF" : "#E6E9F1");
            Find<Ellipse>("StateDot").Fill = Color(live ? "#109A71" : busy ? "#BF7508" : "#78869F");
            var stateText = Find<TextBlock>("StateText");
            stateText.Text = state;
            stateText.Foreground = Color(live ? "#056A50" : busy ? "#8D5505" : "#4B5870");
            message.Foreground = Color(error == null ? "#54617A" : "#AB3E1A");
            message.Text = error ?? (live ? "On your phone, choose this PC as the media output."
                : busy ? "Waiting for your phone. Keep Bluetooth on."
                : scanning ? "Looking for paired phones…"
                : missing ? "Pair your phone with this PC, then refresh the list."
                : "Hear your phone and PC through the same headphones.");
            if (tray != null)
            {
                tray.Text = "AudioHub • " + state;
                toggle.Text = label;
                toggle.Enabled = !scanning;
            }
        }

        private void Settings(string page)
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true }); }
            catch (Exception) { Update("Press Win + I to open Windows Settings."); }
        }

        internal void SetupTray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open AudioHub", null, (s, e) => Restore());
            toggle = new Forms.ToolStripMenuItem();
            toggle.Click += async (s, e) => { Restore(); await ToggleAsync(); };
            menu.Items.Add(toggle);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => View.Close());
            icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray = new Forms.NotifyIcon { Icon = icon, ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Restore(); };
        }

        public void Restore()
        {
            if (closing) return;
            View.Show();
            View.WindowState = WindowState.Normal;
            View.Activate();
        }

        public void Dispose()
        {
            if (closing) return;
            closing = true;
            ++generation;
            timer.Stop();
            receiver.Lost -= Disconnected;
            receiver.Dispose();
            audio.Dispose();
            if (tray != null)
            {
                tray.Visible = false;
                tray.ContextMenuStrip.Dispose();
                tray.Dispose();
                icon.Dispose();
            }
        }
    }
}
