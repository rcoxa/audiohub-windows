using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("AudioHub")]
[assembly: AssemblyDescription("Bluetooth audio receiver for Windows")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace AudioHub
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == StartupService.ServiceArg)
            {
                System.ServiceProcess.ServiceBase.Run(new StartupService());
                return;
            }
            if (args.Any(BluetoothRepair.IsCommand))
            {
                Environment.ExitCode = BluetoothRepair.RunHelper(args);
                return;
            }
            bool client = args.Length == 1 && args[0] == StartupService.ClientArg;
            if (client && (!StartupService.Installed || !StartupService.ClientEnabled)) return;
            const string key = @"Local\AudioHub.Windows.Activate";
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, key, out bool first))
            {
                if (!first) { if (!client) wake.Set(); return; }
                try
                {
                    Ui.Load();
                    var app = new Application();
                    using (var hub = new Hub())
                    {
                        var registration = ThreadPool.RegisterWaitForSingleObject(wake,
                            (s, timeout) => app.Dispatcher.BeginInvoke(new Action(hub.Restore)), null, -1, false);
                        try { hub.Run(args.Contains("--connect") || args.Contains("--conectar"),
                                      client || args.Contains("--tray") || args.Contains("--bandeja"), client); }
                        finally { registration.Unregister(null); }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Ui.StartupError + ex.GetBaseException().Message,
                        "AudioHub", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
