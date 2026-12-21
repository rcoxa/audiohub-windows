using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace AudioHub
{
    internal enum RepairResult { Success = 0, Failed = 1, Canceled = 2, Unavailable = 3 }

    internal static class BluetoothRepair
    {
        internal const string Command = "--restart-bluetooth-audio";
        internal const string PowerCommand = "--disable-bluetooth-power-saving";
        internal const string EnableCommand = "--enable-bluetooth-power-saving";
        internal const string InstallCommand = "--install-audiohub-service";
        internal const string RemoveCommand = "--remove-audiohub-service";
        internal static bool IsCommand(string arg) => arg == Command || arg == PowerCommand ||
            arg == EnableCommand || arg == InstallCommand || arg == RemoveCommand;
        private const string Ticket = @"Local\AudioHub.Windows.Repair.";
        private const string ServiceName = "BthAvctpSvc";

        private static bool Elevated()
        {
            using (var user = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        }

        internal static Task<RepairResult> RestartAsync() => LaunchAsync(Command, null);

        internal static Task<RepairResult> ChangePowerAsync(string adapterId, bool enable) =>
            string.IsNullOrWhiteSpace(adapterId) ? Task.FromResult(RepairResult.Unavailable) :
            LaunchAsync(enable ? EnableCommand : PowerCommand, adapterId);

        internal static Task<RepairResult> ServiceAsync(bool install) =>
            LaunchAsync(install ? InstallCommand : RemoveCommand, null);

        // Bind consent to one operation and one radio. Only the random request
        // ID is passed on the command line. No hardware ID is saved.
        internal static string TicketName(string id, string adapterId, string command = PowerCommand)
        {
            if (adapterId == null) return Ticket + command + "." + id;
            using (var hash = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(command + "|" + id + "|" + adapterId.ToUpperInvariant());
                return Ticket + "Power." + BitConverter.ToString(hash.ComputeHash(bytes));
            }
        }

        // Called only after confirmation. Keep the main application at its
        // original privilege level. No command shell or device input is used.
        private static Task<RepairResult> LaunchAsync(string command, string adapterId) => Task.Run(() =>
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
                using (var ticket = new EventWaitHandle(true, EventResetMode.AutoReset, TicketName(id, adapterId, command), out bool created, access))
                {
                    if (!created) return RepairResult.Failed;
                    var start = new ProcessStartInfo
                    {
                        FileName = Assembly.GetExecutingAssembly().Location,
                        Arguments = command + " " + id,
                        WorkingDirectory = Environment.SystemDirectory,
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    using (var worker = Process.Start(start))
                    {
                        if (worker == null || !worker.WaitForExit(45000)) return RepairResult.Failed;
                        if (worker.ExitCode == (int)RepairResult.Unavailable) return RepairResult.Unavailable;
                        return worker.ExitCode == 0 ? RepairResult.Success : RepairResult.Failed;
                    }
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return RepairResult.Canceled; }
            catch (Exception) { return RepairResult.Failed; }
        });

        private static bool Consume(string name)
        {
            if (!EventWaitHandle.TryOpenExisting(name, EventWaitHandleRights.Synchronize, out var ticket)) return false;
            using (ticket) return ticket.WaitOne(0);
        }

        // The helper accepts only a one-use ticket from a pending request.
        // Running the command by itself cannot trigger a restart.
        internal static int RunHelper(string[] args)
        {
            if (args.Length != 2 || !IsCommand(args[0]) ||
                !Guid.TryParseExact(args[1], "N", out var id)) return 1;
            try
            {
                if (!Elevated()) return 1;
                string key = id.ToString("N");
                if (args[0] == PowerCommand || args[0] == EnableCommand)
                    return (int)Task.Run(() => BluetoothPower.ApplyAsync(
                        adapter => Consume(TicketName(key, adapter, args[0])), args[0] == EnableCommand)).GetAwaiter().GetResult();
                if (!Consume(TicketName(key, null, args[0]))) return 1;
                if (args[0] == Command) return (int)RestartService();
                return StartupService.Configure(args[0] == InstallCommand) ? 0 : 1;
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
