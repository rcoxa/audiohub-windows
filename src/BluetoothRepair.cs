using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace AudioHub
{
    internal enum RepairResult { Success, Canceled, Failed }

    internal static class BluetoothRepair
    {
        internal const string Command = "--restart-bluetooth-audio";
        private const string Ticket = @"Local\AudioHub.Windows.Repair.";
        private const string ServiceName = "BthAvctpSvc";

        private static bool Elevated()
        {
            using (var user = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        }

        // Called only after confirmation. Keep the main application at its
        // original privilege level. No command shell or device input is used.
        internal static Task<RepairResult> RestartAsync() => Task.Run(() =>
        {
            try
            {
                string id = Guid.NewGuid().ToString("N");
                var access = new EventWaitHandleSecurity();
                using (var user = WindowsIdentity.GetCurrent())
                    access.AddAccessRule(new EventWaitHandleAccessRule(user.User, EventWaitHandleRights.FullControl, AccessControlType.Allow));
                access.AddAccessRule(new EventWaitHandleAccessRule(
                    new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                    EventWaitHandleRights.Synchronize, AccessControlType.Allow));
                // A separate worker can finish starting the service even if the
                // user closes the main window after the stop request.
                using (var ticket = new EventWaitHandle(true, EventResetMode.AutoReset, Ticket + id, out bool created, access))
                {
                    if (!created) return RepairResult.Failed;
                    var start = new ProcessStartInfo
                    {
                        FileName = Assembly.GetExecutingAssembly().Location,
                        Arguments = Command + " " + id,
                        WorkingDirectory = Environment.SystemDirectory,
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    using (var worker = Process.Start(start))
                        return worker != null && worker.WaitForExit(45000) && worker.ExitCode == 0
                            ? RepairResult.Success : RepairResult.Failed;
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return RepairResult.Canceled; }
            catch (Exception) { return RepairResult.Failed; }
        });

        // The helper accepts only a one-use ticket from a pending request.
        // Running the command by itself cannot trigger a restart.
        internal static int RunHelper(string[] args)
        {
            if (args.Length != 2 || args[0] != Command || !Guid.TryParseExact(args[1], "N", out var id)) return 1;
            try
            {
                if (!Elevated()) return 1;
                using (var ticket = EventWaitHandle.OpenExisting(Ticket + id.ToString("N"), EventWaitHandleRights.Synchronize))
                {
                    if (!ticket.WaitOne(0)) return 1;
                    return RestartService() == RepairResult.Success ? 0 : 1;
                }
            }
            catch (Exception) { return 1; }
        }

        // Get all three rights before changing anything. ControlService refuses
        // to stop a service with running dependents. It never stops them for us.
        private const int Connect = 1, Query = 4, Start = 16, Stop = 32, StopControl = 1;
        private const int Stopped = 1, Starting = 2, Stopping = 3, Running = 4;

        private static RepairResult RestartService()
        {
            using (var manager = OpenSCManager(null, null, Connect))
            {
                if (manager.IsInvalid) return RepairResult.Failed;
                using (var service = OpenService(manager, ServiceName, Query | Start | Stop))
                {
                    if (service.IsInvalid || !QueryServiceStatus(service, out var status)) return RepairResult.Failed;
                    if (status.State == Running && !ControlService(service, StopControl, out status))
                        return RepairResult.Failed;

                    var watch = Stopwatch.StartNew();
                    int starts = 0;
                    while (watch.Elapsed < TimeSpan.FromSeconds(30))
                    {
                        if (!QueryServiceStatus(service, out status)) { Thread.Sleep(250); continue; }
                        if (status.State == Running) return RepairResult.Success;
                        if (status.State == Stopped)
                        {
                            if (++starts > 3) return RepairResult.Failed;
                            StartService(service, 0, IntPtr.Zero);
                        }
                        else if (status.State != Starting && status.State != Stopping) return RepairResult.Failed;
                        Thread.Sleep(250);
                    }
                    return RepairResult.Failed;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceStatus
        {
            public int Type, State, Accepted, Win32Error, SpecificError, Checkpoint, WaitHint;
        }

        private sealed class ServiceHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            private ServiceHandle() : base(true) { }
            protected override bool ReleaseHandle() => CloseServiceHandle(handle);
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern ServiceHandle OpenSCManager(string machine, string database, int access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern ServiceHandle OpenService(ServiceHandle manager, string name, int access);
        [DllImport("advapi32.dll")]
        private static extern bool QueryServiceStatus(ServiceHandle service, out ServiceStatus status);
        [DllImport("advapi32.dll")]
        private static extern bool ControlService(ServiceHandle service, int control, out ServiceStatus status);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern bool StartService(ServiceHandle service, int argc, IntPtr argv);
        [DllImport("advapi32.dll")]
        private static extern bool CloseServiceHandle(IntPtr handle);
    }
}
