using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;

namespace AudioHub
{
    // The SCM service owns the logon, unlock and resume notifications. Only
    // the interactive user process can own the audio session and tray icon.
    internal class StartupService : ServiceBase
    {
        internal const string ServiceArg = "--windows-service";
        internal const string ClientArg = "--service-client";
        private const string NameInScm = "AudioHubSession";
        private const string SignalName = @"Global\AudioHub.Session.Ready";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private static readonly string Folder = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.ProgramFiles), "AudioHub");
        private static readonly string Exe = Path.Combine(Folder, "AudioHub.exe");
        private static readonly string ServicePath = "\"" + Exe + "\" " + ServiceArg;
        private static readonly string ClientPath = "\"" + Exe + "\" " + ClientArg;
        private EventWaitHandle signal;
        private readonly string eventName;

        public StartupService() : this(SignalName) { }

        internal StartupService(string eventName)
        {
            this.eventName = eventName;
            ServiceName = NameInScm;
            CanHandlePowerEvent = CanHandleSessionChangeEvent = true;
            AutoLog = false;
        }

        protected override void OnStart(string[] args)
        {
            var access = new EventWaitHandleSecurity();
            using (var user = WindowsIdentity.GetCurrent())
                access.AddAccessRule(new EventWaitHandleAccessRule(user.User, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            access.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(
                WellKnownSidType.AuthenticatedUserSid, null), EventWaitHandleRights.Synchronize, AccessControlType.Allow));
            signal = new EventWaitHandle(true, EventResetMode.AutoReset, eventName, out bool created, access);
            if (!created) { signal.Dispose(); signal = null; throw new InvalidOperationException(); }
        }
        protected override void OnStop() { var old = signal; signal = null; old?.Dispose(); }

        protected override void OnSessionChange(SessionChangeDescription change)
        {
            if (change.Reason == SessionChangeReason.SessionLogon || change.Reason == SessionChangeReason.SessionUnlock)
                signal?.Set();
        }

        protected override bool OnPowerEvent(PowerBroadcastStatus status)
        {
            if (status == PowerBroadcastStatus.ResumeAutomatic || status == PowerBroadcastStatus.ResumeSuspend ||
                status == PowerBroadcastStatus.ResumeCritical) signal?.Set();
            return true;
        }

        internal static bool TrySignal(out bool resume, string name = SignalName)
        {
            resume = false;
            try
            {
                if (!EventWaitHandle.TryOpenExisting(name, EventWaitHandleRights.Synchronize, out var handle)) return false;
                using (handle) resume = handle.WaitOne(0);
                return true;
            }
            catch (Exception) { return false; }
        }

        internal static bool FirstOffer(string directory = null)
        {
            try
            {
                directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioHub");
                Directory.CreateDirectory(directory);
                using (File.Open(Path.Combine(directory, "service-offered.txt"), FileMode.CreateNew, FileAccess.Write))
                    return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal static bool Installed
        {
            get
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + NameInScm))
                    return string.Equals(key?.GetValue("ImagePath") as string, ServicePath, StringComparison.OrdinalIgnoreCase);
            }
        }

        internal static bool ClientEnabled
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return string.Equals(key?.GetValue(NameInScm) as string, ClientPath, StringComparison.OrdinalIgnoreCase);
            }
        }

        internal static void SetClient(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled && Installed) key.SetValue(NameInScm, ClientPath);
                else if (ClientEnabled) key.DeleteValue(NameInScm, false);
            }
            if (ClientEnabled != enabled) throw new IOException();
        }

        // Elevated, ticketed operation. Use the protected Program Files copy
        // rather than registering a service in a writable download directory.
        internal static bool Configure(bool install)
        {
            var manager = OpenSCManager(null, null, install ? 3 : 1);
            if (manager == IntPtr.Zero) return false;
            try
            {
                if (install)
                {
                    if (Installed) return EnsureRunning();
                    if (Directory.Exists(Folder) || File.Exists(Folder)) return false;
                    var acl = new DirectorySecurity();
                    acl.SetAccessRuleProtection(true, false);
                    foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid,
                        WellKnownSidType.BuiltinUsersSid, WellKnownSidType.LocalServiceSid })
                    {
                        bool system = sid == WellKnownSidType.LocalSystemSid || sid == WellKnownSidType.BuiltinAdministratorsSid;
                        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null),
                            system ? FileSystemRights.FullControl : FileSystemRights.ReadAndExecute,
                            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                    }
                    Directory.CreateDirectory(Folder, acl);
                    if ((File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0) return false;
                    bool copied = false, ok = false;
                    IntPtr service = IntPtr.Zero;
                    try
                    {
                        File.Copy(Assembly.GetExecutingAssembly().Location, Exe, false);
                        copied = true;
                        service = CreateService(manager, NameInScm, "AudioHub", 0x10014, 0x10, 2, 1, ServicePath,
                            null, IntPtr.Zero, null, @"NT AUTHORITY\LocalService", null);
                        if (service == IntPtr.Zero) return false;
                        return ok = EnsureRunning();
                    }
                    finally
                    {
                        if (service != IntPtr.Zero)
                        {
                            if (!ok) DeleteService(service);
                            CloseServiceHandle(service);
                        }
                        if (!ok && copied) Cleanup();
                    }
                }
                if (!Installed || (File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0) return false;
                var current = OpenService(manager, NameInScm, 0x10000);
                if (current == IntPtr.Zero) return false;
                try
                {
                    using (var service = new ServiceController(NameInScm))
                    {
                        if (service.Status != ServiceControllerStatus.Stopped)
                        {
                            if (service.DependentServices.Length != 0) return false;
                            if (service.Status != ServiceControllerStatus.StopPending) service.Stop();
                            service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(12));
                        }
                    }
                    if (!DeleteService(current)) return false;
                }
                finally { CloseServiceHandle(current); }
                // A running tray client can keep the installed image locked.
                // Removing the registration must still clear sign-in startup.
                try { Cleanup(); }
                catch (IOException) { MoveFileEx(Exe, null, 4); MoveFileEx(Folder, null, 4); }
                catch (UnauthorizedAccessException) { MoveFileEx(Exe, null, 4); MoveFileEx(Folder, null, 4); }
                return true;
            }
            finally { CloseServiceHandle(manager); }
        }

        private static bool EnsureRunning()
        {
            using (var service = new ServiceController(NameInScm))
            {
                if (service.Status == ServiceControllerStatus.Stopped) service.Start();
                service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(12));
                return true;
            }
        }

        private static void Cleanup()
        {
            // If the signed-in client still has the image mapped, remove the
            // renamed old copy at reboot. Never recursively remove a directory.
            if (File.Exists(Exe))
            {
                string old = Path.Combine(Folder, "retired-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Move(Exe, old);
                try { File.Delete(old); }
                catch (IOException) { MoveFileEx(old, null, 4); }
                catch (UnauthorizedAccessException) { MoveFileEx(old, null, 4); }
            }
            try { Directory.Delete(Folder, false); }
            catch (IOException) { MoveFileEx(Folder, null, 4); }
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenSCManager(string host, string database, int access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateService(IntPtr manager, string name, string display, int access, int type,
            int start, int error, string path, string group, IntPtr tag, string dependencies, string user, string password);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenService(IntPtr manager, string name, int access);
        [DllImport("advapi32.dll")] private static extern bool DeleteService(IntPtr handle);
        [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool MoveFileEx(string path, string to, int flags);
    }
}
