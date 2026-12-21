using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace AudioHub
{
    internal sealed partial class Hub
    {
        private bool serviceClient, serviceBusy, offered, serviceReady;
        private int serviceTicks;

        private Task OfferStartupAsync()
        {
            if (offered || serviceClient || closing) return Task.CompletedTask;
            offered = true;
            return StartupService.FirstOffer() && !StartupService.Installed
                ? ConfigureStartupAsync(true) : Task.CompletedTask;
        }

        private async Task ConfigureStartupAsync(bool initial)
        {
            if (serviceBusy || closing) return;
            serviceBusy = true;
            var button = Find<Button>("Service");
            button.IsEnabled = false;
            try
            {
                var install = !StartupService.Installed;
                var question = install ? Ui.InstallService : Ui.RemoveService;
                if (initial) question += "\n\n" + Ui.Once;
                if (MessageBox.Show(View, question, Ui.Service, MessageBoxButton.YesNo, MessageBoxImage.Question,
                    MessageBoxResult.No) != MessageBoxResult.Yes) return;

                var result = await BluetoothRepair.ServiceAsync(install);
                if (result == RepairResult.Canceled) return;
                if (result != RepairResult.Success) throw new InvalidOperationException();
                StartupService.SetClient(install);
                if (!install) serviceClient = false;
                if (!closing) MessageBox.Show(View, install ? Ui.ServiceOn : Ui.ServiceOff, Ui.Service);
            }
            catch (Exception) { if (!closing) MessageBox.Show(View, Ui.ServiceFailed, Ui.Service); }
            finally { serviceBusy = false; button.IsEnabled = true; }
        }

        // In the sign-in client, service start, unlock and resume are reasons
        // to try the only available phone. A manual choice takes precedence.
        private async Task PollServiceAsync()
        {
            if (serviceBusy || scanning) return;
            if (!StartupService.TrySignal(out bool wake))
            {
                if (serviceReady && phase != Phase.Idle) connection.Stop();
                serviceReady = false;
                return;
            }
            bool starting = !serviceReady || wake;
            serviceReady = true;
            if (phase != Phase.Idle || (!starting && ++serviceTicks % 30 != 0)) return;
            await ScanAsync();
            if (!closing && serviceClient && phones.Length == 1 && phase == Phase.Idle &&
                connection.AutoRetry && StartupService.TrySignal(out _))
                await connection.StartAsync(phones[0]);
        }
    }
}
