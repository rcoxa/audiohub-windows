using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace AudioHub
{
    internal sealed class SoundPanel : IDisposable
    {
        private readonly Window window;
        private readonly Slider slider;
        private readonly Button mute;
        private readonly TextBlock percent, speaker;
        private readonly StackPanel meter;
        private readonly DispatcherTimer peakTimer = new DispatcherTimer();
        private readonly Brush accent, empty, signal;
        private Volume volume;
        private readonly PhoneSignal phoneSignal = new PhoneSignal();
        private string phone;
        public Signal PhoneState => phoneSignal.State;
        private int lit, ticks;
        private bool reading;
        private double envelope;
        private const int Bars = 24;
        private T Find<T>(string name) where T : class => (T)window.FindName(name);

        public SoundPanel(Window window)
        {
            this.window = window;
            slider = Find<Slider>("Level");
            mute = Find<Button>("Mute");
            speaker = Find<TextBlock>("Speaker");
            percent = Find<TextBlock>("Percent");
            meter = Find<StackPanel>("Meter");
            accent = (Brush)window.FindResource("Accent");
            empty = Hub.Color("#E0E4EE");
            signal = Hub.Color("#139E82");
            for (int i = 0; i < Bars; ++i)
                meter.Children.Add(new Border { Background = empty, Width = 4,
                    CornerRadius = new CornerRadius(2), Margin = new Thickness(2, 0, 0, 0) });

            Find<Button>("Playback").Click += (s, e) => Pick("Playback", Flow.Render);
            Find<Button>("Microphone").Click += (s, e) => Pick("Microphone", Flow.Capture);

            slider.ValueChanged += (s, e) =>
            {
                if (reading || volume == null) return;
                try
                {
                    volume.Percent = (int)Math.Round(slider.Value);
                    percent.Text = volume.Percent + "%";
                }
                catch (Exception) { ReleaseVolume(); }
            };
            mute.Click += (s, e) =>
            {
                if (volume == null) return;
                try { volume.Muted = !volume.Muted; ReadVolume(); }
                catch (Exception) { ReleaseVolume(); }
            };
            peakTimer.Interval = TimeSpan.FromMilliseconds(65);
            peakTimer.Tick += (s, e) => Tick();
        }

        public void SetVisible(bool visible)
        {
            if (visible) { Refresh(); peakTimer.Start(); }
            else { peakTimer.Stop(); ReleaseVolume(); }
        }

        public void MonitorPhone(string name)
        {
            phone = name;
            phoneSignal.Select(volume?.Id, phone);
        }

        public void Refresh()
        {
            var current = CurrentOutput = Draw("Playback", Flow.Render, Ui.NoOutput);
            CurrentMic = Draw("Microphone", Flow.Capture, Ui.NoMic);
            Find<Button>("Record").IsEnabled = CurrentMic != null;
            if (current == null || current.Id != volume?.Id)
            {
                ReleaseVolume();
                if (current == null) return;
                try { volume = new Volume(current.Id); }
                catch (Exception) { return; }
                phoneSignal.Select(current.Id, phone);
            }
            try { ReadVolume(); }
            catch (Exception) { ReleaseVolume(); }
        }

        public Endpoint CurrentOutput { get; private set; }
        public Endpoint CurrentMic { get; private set; }

        private static Endpoint[] Devices(Flow flow)
        {
            try { return Outputs.List(flow); }
            catch (Exception) { return Array.Empty<Endpoint>(); }
        }

        private Endpoint Draw(string key, Flow flow, string missing)
        {
            var devices = Devices(flow);
            var current = devices.FirstOrDefault(d => d.IsDefault);
            var button = Find<Button>(key);
            var label = current?.Name ?? (devices.Length == 0 ? missing : Ui.ChooseDevice);
            button.IsEnabled = devices.Length != 0;
            button.ToolTip = label;
            Find<TextBlock>(key + "Name").Text = label;
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, label);
            return current;
        }

        internal static ContextMenu DeviceMenu(Endpoint[] devices, Action<Endpoint> choose)
        {
            var menu = new ContextMenu { Placement = PlacementMode.Bottom, MaxHeight = 400 };
            foreach (var device in devices)
            {
                var title = device.Name;
                var same = devices.Where(d => d.Name == device.Name).OrderBy(d => d.Id).ToArray();
                if (same.Length > 1) title += " (" + (Array.IndexOf(same, device) + 1) + ")";
                var item = new MenuItem
                {
                    IsChecked = device.IsDefault,
                    Header = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, MaxWidth = 365 },
                    ToolTip = device.IsCommunications ? Ui.CommunicationsDevice : Ui.SetBoth,
                    Padding = new Thickness(6, 7, 10, 7)
                };
                item.Click += (s, e) => choose(device);
                menu.Items.Add(item);
            }
            return menu;
        }

        private void Pick(string key, Flow flow)
        {
            var devices = Devices(flow);
            if (devices.Length == 0) { Refresh(); return; }
            var menu = DeviceMenu(devices, selected =>
            {
                try { Outputs.Switch(selected); }
                catch (Exception)
                {
                    MessageBox.Show(window, Ui.SwitchFailed,
                        "AudioHub", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                Refresh();
            });
            menu.PlacementTarget = Find<Button>(key);
            menu.IsOpen = true;
        }

        private void ReadVolume()
        {
            if (volume == null) return;
            var muted = volume.Muted;
            var level = volume.Percent;
            reading = true;
            try { if (!slider.IsMouseCaptureWithin) slider.Value = level; }
            finally { reading = false; }
            slider.IsEnabled = mute.IsEnabled = true;
            slider.Opacity = muted ? .5 : 1;
            speaker.Text = muted ? "\uE74F" : level > 66 ? "\uE995" : level > 33 ? "\uE994" : "\uE993";
            percent.Text = level + "%";
            mute.ToolTip = muted ? Ui.Unmute : Ui.Mute;
            System.Windows.Automation.AutomationProperties.SetName(mute, mute.ToolTip.ToString());
        }

        private void Tick()
        {
            if (volume == null) return;
            try
            {
                if (++ticks % 6 == 0) ReadVolume();
                var peak = volume.Peak;
                phoneSignal.Sample();
                meter.Visibility = peak < 0 ? Visibility.Hidden : Visibility.Visible;
                envelope = Math.Max(Math.Max(0, peak), envelope * .78);
                // 2 dB per segment, from -48 dBFS to full scale.
                Paint(Math.Max(0, Math.Min(Bars, Bars + (int)Math.Floor(10 * Math.Log10(Math.Max(.0001, envelope))))));
            }
            catch (Exception) { ReleaseVolume(); }
        }

        private void Paint(int count)
        {
            while (lit < count) ((Border)meter.Children[lit++]).Background = signal;
            while (lit > count) ((Border)meter.Children[--lit]).Background = empty;
        }

        private void ReleaseVolume()
        {
            phoneSignal.Dispose();
            volume?.Dispose();
            volume = null;
            slider.IsEnabled = mute.IsEnabled = false;
            percent.Text = "–";
            envelope = 0;
            Paint(0);
        }

        public void Dispose() => SetVisible(false);
    }
}
