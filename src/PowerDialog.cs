using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace AudioHub
{
    internal sealed class PowerDialog
    {
        private readonly ComboBox radios;
        private readonly TextBlock name, status;
        private readonly Button apply, refresh;
        private bool busy, closed;
        public Window View { get; }
        private LocalRadio Selected => radios.SelectedItem as LocalRadio;

        public PowerDialog(Window owner)
        {
            View = Tools.Dialog(owner, "Power.xaml");
            radios = (ComboBox)View.FindName("Radios");
            name = (TextBlock)View.FindName("RadioName");
            status = (TextBlock)View.FindName("PowerStatus");
            apply = (Button)View.FindName("DisablePower");
            refresh = (Button)View.FindName("RefreshPower");
            radios.SelectionChanged += (s, e) => { if (!busy) ShowState(); };
            refresh.Click += async (s, e) => await RefreshAsync();
            apply.Click += async (s, e) => await DisableAsync(radio =>
                MessageBox.Show(View, string.Format(Ui.PowerQuestion, radio.Name), Ui.PowerTitle,
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes,
                BluetoothRepair.DisablePowerSavingAsync);
            View.Loaded += async (s, e) => await RefreshAsync();
            View.Closed += (s, e) => closed = true;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            radios.IsEnabled = refresh.IsEnabled = !value;
            apply.IsEnabled = !value && CanDisable(Selected);
        }

        private void Tell(string text, string color = "#54617A")
        {
            status.Text = text;
            status.Foreground = Hub.Color(color);
        }

        private static bool CanDisable(LocalRadio radio) =>
            radio?.State == PowerSaving.Enabled || radio?.State == PowerSaving.NeedsAdmin;

        private void ShowState()
        {
            apply.IsEnabled = !busy && CanDisable(Selected);
            if (Selected == null) { Tell(radios.Items.Count == 0 ? Ui.NoRadio : Ui.ChooseRadio); return; }
            switch (Selected.State)
            {
                case PowerSaving.Enabled: Tell(Ui.PowerOn, "#4538BA"); break;
                case PowerSaving.Disabled: Tell(Ui.PowerOff, "#056A50"); break;
                case PowerSaving.Unsupported: Tell(Ui.PowerUnsupported); break;
                case PowerSaving.NeedsAdmin: Tell(Ui.PowerAdmin); break;
                default: Tell(Ui.PowerUnknown, "#AB3E1A"); break;
            }
        }

        internal void Present(LocalRadio[] list)
        {
            SetBusy(true);
            radios.ItemsSource = list;
            radios.SelectedIndex = list.Length == 1 ? 0 : -1;
            radios.Visibility = list.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            name.Visibility = list.Length == 1 ? Visibility.Visible : Visibility.Collapsed;
            name.Text = Selected?.Name ?? "";
            SetBusy(false);
            ShowState();
        }

        private async Task RefreshAsync()
        {
            if (busy || closed) return;
            SetBusy(true);
            Tell(Ui.PowerReading);
            try
            {
                var list = await BluetoothPower.ScanAsync();
                if (!closed) Present(list);
            }
            catch (Exception)
            {
                if (closed) return;
                Present(Array.Empty<LocalRadio>());
                Tell(Ui.PowerUnknown, "#AB3E1A");
            }
        }

        internal async Task DisableAsync(Func<LocalRadio, bool> confirm, Func<string, Task<RepairResult>> change)
        {
            var radio = Selected;
            if (closed || busy || !CanDisable(radio)) return;
            SetBusy(true);
            try
            {
                if (!confirm(radio) || closed || Selected != radio) return;
                Tell(Ui.PowerApplying);
                var result = await change(radio.Id);
                if (closed) return;
                if (result == RepairResult.Success)
                {
                    radio.State = PowerSaving.Disabled;
                    ShowState();
                }
                else if (result == RepairResult.Canceled) Tell(Ui.PowerCanceled);
                else
                {
                    radio.State = PowerSaving.Unknown;
                    Tell(result == RepairResult.Unavailable ? Ui.PowerMissing : Ui.PowerFailed, "#AB3E1A");
                }
            }
            catch (Exception) { if (!closed) Tell(Ui.PowerFailed, "#AB3E1A"); }
            finally { if (!closed) SetBusy(false); }
        }
    }
}
