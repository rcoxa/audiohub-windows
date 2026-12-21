using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("AudioHub")]
[assembly: AssemblyDescription("Bluetooth audio receiver for Windows")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace AudioHub
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            const string key = @"Local\AudioHub.Windows.Activate";
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, key, out bool first))
            {
                if (!first) { wake.Set(); return; }
                try
                {
                    var app = new Application();
                    using (var hub = new Hub())
                    {
                        var registration = ThreadPool.RegisterWaitForSingleObject(wake,
                            (s, timeout) => app.Dispatcher.BeginInvoke(new Action(hub.Restore)), null, -1, false);
                        try { hub.Run(args.Contains("--connect"), args.Contains("--tray")); }
                        finally { registration.Unregister(null); }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not start AudioHub.\n" + ex.GetBaseException().Message,
                        "AudioHub", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
