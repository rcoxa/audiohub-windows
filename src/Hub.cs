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
    internal sealed partial class Hub : IDisposable
    {
        private readonly Connection connection;
        private Phase phase => connection.State;
        private readonly SoundPanel audio;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly Button source, refresh, connect;
        private readonly TextBlock phoneName, message;
        private Phone[] phones = Array.Empty<Phone>();
        private Phone selected;
        private bool scanning, closing;
        private int poll;
        private Signal lastSignal;
        private Forms.NotifyIcon tray;
        private Forms.ToolStripMenuItem toggle;
        private System.Drawing.Icon icon;
        public Window View { get; }
        public bool Live => connection.Live;
        private T Find<T>(string name) where T : class => (T)View.FindName(name);

        private static readonly Dictionary<string, Brush> palette = new Dictionary<string, Brush>();
        public static Brush Color(string hex)
        {
            if (palette.TryGetValue(hex, out Brush brush)) return brush;
            brush = (Brush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return palette[hex] = brush;
        }

        public Hub() : this(new Connection(new Receiver(), Receiver.FindAsync)) { }

        internal Hub(Connection connection)
        {
            this.connection = connection;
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
            Find<Button>("Power").Click += (s, e) => new PowerDialog(View).View.ShowDialog();
            Find<Button>("Service").Click += async (s, e) => await ConfigureStartupAsync(false);
            Find<Button>("Files").Click += (s, e) => new FilesDialog(View, selected).View.ShowDialog();
            Find<Button>("Record").Click += (s, e) =>
            {
                audio.Refresh();
                if (audio.CurrentMic == null) { Update(Ui.ChooseWindowsMic); return; }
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
            connection.Changed += ConnectionChanged;
            Find<Button>("LanguagePicker").Click += (s, e) => ChooseLanguage();
            Find<Button>("RetryNow").Click += async (s, e) => await connection.RetryNowAsync();
            Find<Button>("Repair").Click += async (s, e) => await connection.RepairAsync(
                () => MessageBox.Show(View, Ui.RepairQuestion, "AudioHub", MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes,
                BluetoothRepair.RestartAsync);
            Find<CheckBox>("AutoRetry").Click += (s, e) =>
                connection.SetAutoRetry(Find<CheckBox>("AutoRetry").IsChecked == true);
            View.StateChanged += (s, e) =>
            {
                if (View.WindowState == WindowState.Minimized && tray != null) View.Hide();
            };
            View.IsVisibleChanged += (s, e) => audio.SetVisible(View.IsVisible && !closing);
            View.Closed += (s, e) => Dispose();
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += async (s, e) =>
            {
                if (closing) return;
                await connection.PollAsync();
                if (!closing && serviceClient) await PollServiceAsync();
                if (closing || !View.IsVisible) return;
                if (phase == Phase.Waiting || (phase == Phase.Live && audio.PhoneState != lastSignal)) Update();
                if (++poll % 2 == 0) audio.Refresh();
                if (selected == null && poll % 10 == 0) await ScanAsync();
            };
            ApplyLanguage();
        }

        internal void ApplyLanguage()
        {
            Ui.Apply(View.Resources);
            Find<TextBlock>("LanguageCode").Text = Ui.Portuguese ? "PT" : "EN";
            if (View.IsVisible) audio.Refresh();
            if (tray != null)
            {
                tray.ContextMenuStrip.Items[0].Text = Ui.OpenApp;
                tray.ContextMenuStrip.Items[3].Text = Ui.Exit;
            }
            Update();
        }

        private void ChooseLanguage()
        {
            var button = Find<Button>("LanguagePicker");
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (Language mode in Enum.GetValues(typeof(Language)))
            {
                var entry = new MenuItem
                {
                    Header = mode == Language.Automatic ? Ui.Automatic :
                        mode == Language.Portuguese ? "Português" : "English",
                    IsChecked = mode == Ui.Mode,
                    Padding = new Thickness(6, 6, 12, 6)
                };
                entry.Click += (s, e) =>
                {
                    bool saved = Ui.Select(mode);
                    ApplyLanguage();
                    if (!saved) MessageBox.Show(View, Ui.LanguageSaveFailed, "AudioHub");
                };
                menu.Items.Add(entry);
            }
            menu.IsOpen = true;
        }

        public void Run(bool autoConnect, bool minimize, bool client = false)
        {
            serviceClient = client;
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
                    catch (Exception) { Update(Ui.CheckOutput); }
                }
                if (minimize && !closing && (!autoConnect || Live)) View.WindowState = WindowState.Minimized;
                if (!closing && View.IsVisible) await OfferStartupAsync();
            };
            Application.Current.Run(View);
        }

        public async Task ScanAsync()
        {
            if (scanning || phase != Phase.Idle || closing) return;
            connection.Stop();
            scanning = true;
            audio.Refresh();
            Update();
            string error = null;
            try
            {
                var found = await Receiver.FindAsync();
                phones = found;
                selected = (selected == null ? null : Connection.Match(selected, found)) ?? found.FirstOrDefault();
            }
            catch (Exception)
            {
                selected = null;
                phones = Array.Empty<Phone>();
                error = Ui.RefreshFailed;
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
                item.Click += (s, e) => { selected = phone; connection.Stop(); Update(); };
                menu.Items.Add(item);
            }
            if (phones.Length != 0) menu.Items.Add(new Separator());
            var add = new MenuItem { Header = Ui.PairAnother };
            add.Click += (s, e) => Settings("bluetooth");
            menu.Items.Add(add);
            menu.IsOpen = true;
        }

        public async Task ToggleAsync()
        {
            if (closing || scanning) return;
            if (serviceClient) serviceClient = false;
            if (phase != Phase.Idle) { connection.Stop(); return; }
            if (selected == null) { Settings("bluetooth"); return; }
            await connection.StartAsync(selected);
        }

        private void ConnectionChanged()
        {
            if (closing) return;
            if (connection.Target != null) selected = connection.Target;
            bool unique = Live && phones.Count(p => string.Equals(p.Name, selected.Name, StringComparison.OrdinalIgnoreCase)) == 1;
            audio.MonitorPhone(unique ? selected.Name : null);
            Update();
        }

        private void Update(string error = null)
        {
            bool live = phase == Phase.Live;
            bool repairing = phase == Phase.Repairing;
            bool busy = phase == Phase.Opening || repairing;
            bool waiting = phase == Phase.Waiting;
            bool retry = waiting || connection.Recovering;
            bool missing = selected == null;
            error = error ?? connection.Error;
            if (waiting) error += " " + string.Format(Ui.RetryIn, connection.Remaining);
            if (phase == Phase.Idle && connection.Error != null && !scanning && selected != null)
                error += " " + Ui.RetryHint;
            string state = live ? Ui.Connected : repairing ? Ui.Repairing : retry ? Ui.Retrying : busy ? Ui.Connecting : scanning ? Ui.Searching : Ui.Disconnected;
            View.Title = "AudioHub — " + state;
            string label = live ? Ui.Disconnect : repairing ? Ui.Repairing : retry ? Ui.StopRetry : busy ? Ui.Cancel :
                           missing && !scanning ? Ui.PairPhone : Ui.Connect;
            phoneName.Text = scanning ? Ui.SearchingPhones : selected?.Name ?? Ui.NoPhones;
            source.ToolTip = live || busy || waiting ? phoneName.Text : Ui.ChoosePhone;
            source.IsHitTestVisible = source.Focusable = !scanning && phase == Phase.Idle;
            Find<TextBlock>("Chevron").Visibility = source.Focusable ? Visibility.Visible : Visibility.Collapsed;
            refresh.IsEnabled = !scanning && phase == Phase.Idle;
            refresh.Visibility = phase == Phase.Idle ? Visibility.Visible : Visibility.Collapsed;
            var retryButton = Find<Button>("RetryNow");
            retryButton.Visibility = waiting || live ? Visibility.Visible : Visibility.Collapsed;
            retryButton.Content = live ? Ui.Reopen : Ui.RetryNow;
            retryButton.ToolTip = Ui.ReopenHint;
            Find<Button>("Repair").Visibility = connection.CanRepair ? Visibility.Visible : Visibility.Collapsed;
            Find<CheckBox>("AutoRetry").IsEnabled = !repairing;
            Find<Button>("Power").IsEnabled = !repairing;
            connect.IsEnabled = !scanning && !repairing;
            connect.Foreground = live || busy || waiting ? Color("#4538BA") : Brushes.White;
            connect.Background = live || busy || waiting ? Color("#EEECFF") : Color("#5145CF");
            Find<TextBlock>("ConnectLabel").Text = label;
            Find<TextBlock>("ConnectGlyph").Text = live ? "\uE7E8" : repairing ? "\uE777" : (busy || waiting) ? "\uE711" : "\uE702";
            Find<Border>("Pill").Background = Color(live ? "#D9F5EB" : (busy || waiting) ? "#FFF0CF" : "#E6E9F1");
            Find<Ellipse>("StateDot").Fill = Color(live ? "#109A71" : (busy || waiting) ? "#BF7508" : "#78869F");
            var stateText = Find<TextBlock>("StateText");
            stateText.Text = state;
            stateText.Foreground = Color(live ? "#056A50" : (busy || waiting) ? "#8D5505" : "#4B5870");
            lastSignal = audio.PhoneState;
            string hint = lastSignal == Signal.Playing ? Ui.PhonePlaying : lastSignal == Signal.Quiet ? Ui.PhoneQuiet :
                          lastSignal == Signal.Muted ? Ui.PhoneMuted : Ui.MediaHint;
            message.Foreground = Color(error != null || (live && lastSignal == Signal.Muted) ? "#AB3E1A" :
                                       live && lastSignal == Signal.Playing ? "#056A50" : "#54617A");
            message.Text = error ?? (live ? hint
                : repairing ? Ui.RepairProgress
                : busy ? (retry ? Ui.Restarting : Ui.WaitingForPhone)
                : scanning ? Ui.FindingPhones
                : missing ? Ui.PairHelp
                : Ui.ListenTogether);
            if (tray != null)
            {
                tray.Text = "AudioHub • " + state;
                toggle.Text = label;
                toggle.Enabled = connect.IsEnabled;
            }
        }

        private void Settings(string page)
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true }); }
            catch (Exception) { Update(Ui.SettingsHelp); }
        }

        internal void SetupTray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add(Ui.OpenApp, null, (s, e) => Restore());
            toggle = new Forms.ToolStripMenuItem();
            toggle.Click += async (s, e) => { Restore(); await ToggleAsync(); };
            menu.Items.Add(toggle);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(Ui.Exit, null, (s, e) => View.Close());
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
            _ = OfferStartupAsync();
        }

        public void Dispose()
        {
            if (closing) return;
            closing = true;
            timer.Stop();
            connection.Changed -= ConnectionChanged;
            connection.Dispose();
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
