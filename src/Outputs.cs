using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace AudioHub
{
    internal enum Flow { Render, Capture }

    internal sealed class Endpoint
    {
        public string Id { get; }
        public string Name { get; }
        public Flow Flow { get; }
        public bool IsDefault { get; }
        public bool IsCommunications { get; }

        public Endpoint(string id, string name, Flow flow, bool selected, bool communications)
        {
            Id = id;
            Name = name;
            Flow = flow;
            IsDefault = selected;
            IsCommunications = communications;
        }
    }

    internal static class Outputs
    {
        private static readonly Guid DeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid PolicyConfig = new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
        internal static IMMDeviceEnumerator Create() =>
            (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(DeviceEnumerator));

        internal static void Release(object item)
        {
            if (item != null) Marshal.ReleaseComObject(item);
        }

        internal static T Activate<T>(IMMDevice device)
        {
            var id = typeof(T).GUID;
            device.Activate(ref id, 23, IntPtr.Zero, out object service);
            return (T)service;
        }

        private static string NameOf(IMMDevice device)
        {
            var key = new PropertyKey { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
            device.OpenPropertyStore(0, out IPropertyStore properties);
            var value = new PropVariant();
            try
            {
                properties.GetValue(ref key, out value);
                return value.type == 31 ? Marshal.PtrToStringUni(value.text) : null;
            }
            finally { PropVariantClear(ref value); Release(properties); }
        }

        private static string ReadDefault(IMMDeviceEnumerator all, int role, Flow flow)
        {
            if (all.GetDefaultAudioEndpoint((int)flow, role, out IMMDevice device) < 0) return null;
            try { device.GetId(out string id); return id; }
            finally { Release(device); }
        }

        public static string DefaultId(int role = 1, Flow flow = Flow.Render)
        {
            var all = Create();
            try { return ReadDefault(all, role, flow); }
            finally { Release(all); }
        }

        public static Endpoint[] List(Flow flow = Flow.Render)
        {
            var result = new List<Endpoint>();
            var all = Create();
            IMMDeviceCollection devices = null;
            try
            {
                var selected = ReadDefault(all, 1, flow);
                var communications = ReadDefault(all, 2, flow);
                all.EnumAudioEndpoints((int)flow, 1, out devices); // DEVICE_STATE_ACTIVE
                devices.GetCount(out uint count);
                for (uint i = 0; i < count; ++i)
                {
                    IMMDevice device = null;
                    try
                    {
                        devices.Item(i, out device);
                        device.GetId(out string id);
                        var name = NameOf(device);
                        if (!string.IsNullOrEmpty(name)) result.Add(new Endpoint(id, name, flow, id == selected, id == communications));
                    }
                    catch (COMException) { /* Removed during enumeration. */ }
                    finally { Release(device); }
                }
            }
            finally { Release(devices); Release(all); }
            return result.OrderByDescending(o => o.IsDefault).ThenBy(o => o.Name).ThenBy(o => o.Id).ToArray();
        }

        // Only a user action may change the defaults. Media and communications
        // can have separate defaults. Restore any roles already moved if a later one fails.
        public static void Switch(Endpoint target, bool callsOnly = false)
        {
            if (target == null || !List(target.Flow).Any(o => o.Id == target.Id))
                throw new InvalidOperationException("Reconnect the device and try again.");
            var roles = callsOnly ? new[] { 2 } : new[] { 0, 1, 2 };
            var originals = roles.ToDictionary(role => role, role => DefaultId(role, target.Flow));
            if (originals.Values.All(id => id == target.Id)) return;
            var policy = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(PolicyConfig));
            try
            {
                foreach (var role in roles)
                    if (DefaultId(role, target.Flow) != target.Id) policy.SetDefaultEndpoint(target.Id, role);
                if (roles.Any(role => DefaultId(role, target.Flow) != target.Id))
                    throw new InvalidOperationException("Choose a device in Windows Sound settings.");
            }
            catch
            {
                foreach (var role in roles)
                {
                    try
                    {
                        var old = originals[role];
                        if (old != null && old != target.Id && DefaultId(role, target.Flow) == target.Id)
                            policy.SetDefaultEndpoint(old, role);
                    }
                    catch (COMException) { /* Device removed while switching. */ }
                }
                throw;
            }
            finally { Release(policy); }
        }

        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
    }

    // The application is compiled for x64. Only the VT_LPWSTR member is read.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct PropVariant { [FieldOffset(0)] public ushort type; [FieldOffset(8)] public IntPtr text; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyKey { public Guid fmtid; public uint pid; }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, uint mask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        void Activate(ref Guid iid, uint context, IntPtr options, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        void OpenPropertyStore(uint mode, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfig
    {
        // Unused entries preserve the order of the native vtable.
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
