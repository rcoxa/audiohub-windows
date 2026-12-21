using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace AudioHub
{
    internal enum PowerSaving { Enabled, Disabled, Unsupported, NeedsAdmin, Unknown }

    internal sealed class LocalRadio
    {
        public string Id { get; }
        public string Name { get; }
        public PowerSaving State { get; set; }

        public LocalRadio(string id, string name, PowerSaving state)
        {
            Id = id;
            Name = name;
            State = state;
        }

        public override string ToString() => Name;
    }

    internal static class BluetoothPower
    {
        private const string Instance = "System.Devices.DeviceInstanceId";
        private const string Location = "{A45C254E-DF1C-4EFD-8020-67D146A850E0} 15";

        // Only the OS list of local Bluetooth adapter interfaces is authoritative.
        // Paired devices and shared USB hubs are never enumerated as candidates.
        private static async Task<string[]> RadioIdsAsync()
        {
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
            {
                var interfaces = await Bounded.Wait(DeviceInformation.FindAllAsync(
                    BluetoothAdapter.GetDeviceSelector(), new[] { Instance }).AsTask(timeout.Token), timeout.Token);
                return interfaces.Where(d => d.IsEnabled)
                    .Select(d => d.Properties.TryGetValue(Instance, out var value) ? value as string : null)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }

        public static Task<LocalRadio[]> ScanAsync() => Task.Run(async () =>
        {
            var ids = await RadioIdsAsync();
            var radios = new List<LocalRadio>();
            foreach (string id in ids)
            {
                // The adapter interface name may contain the computer name.
                // Read the actual device description instead.
                string name = "Bluetooth";
                try
                {
                    using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
                    {
                        var device = await Bounded.Wait(DeviceInformation.CreateFromIdAsync(id, new[] { Location },
                            DeviceInformationKind.Device).AsTask(timeout.Token), timeout.Token);
                        if (!string.IsNullOrWhiteSpace(device?.Name)) name = device.Name;
                        if (ids.Length > 1 && device != null && device.Properties.TryGetValue(Location, out var location)
                            && !string.IsNullOrWhiteSpace(location as string)) name += " · " + location;
                    }
                }
                catch (Exception) { /* The label is optional. Only the instance ID is used to match. */ }
                if (ids.Length > 1) name = (radios.Count + 1) + ". " + name;
                radios.Add(new LocalRadio(id, name, Access(id, null)));
            }
            return radios.ToArray();
        });

        internal static bool Matches(string id, string instance, bool active) =>
            active && !string.IsNullOrWhiteSpace(id) &&
            string.Equals(id + "_0", instance, StringComparison.OrdinalIgnoreCase);

        // Use the same driver-managed switch as Device Manager. Do not edit
        // registry values, global USB policies, radio power or wake permissions.
        private static PowerSaving Access(string id, bool? desired)
        {
            try
            {
                using (var query = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM MSPower_DeviceEnable"))
                {
                    query.Options.Timeout = TimeSpan.FromSeconds(6);
                    using (var rows = query.Get())
                    {
                        ManagementObject match = null;
                        try
                        {
                            foreach (ManagementObject row in rows)
                            {
                                try
                                {
                                    if (!Matches(id, row["InstanceName"] as string, row["Active"] is true)) continue;
                                    if (match != null) return PowerSaving.Unsupported;
                                    match = row;
                                }
                                finally { if (!ReferenceEquals(match, row)) row.Dispose(); }
                            }
                            if (match == null || !(match["Enable"] is bool enabled)) return PowerSaving.Unsupported;
                            if (desired.HasValue && desired.Value != enabled)
                            {
                                match["Enable"] = desired.Value;
                                match.Put(new PutOptions { Type = PutType.UpdateOnly, Timeout = TimeSpan.FromSeconds(8) });
                            }
                            return enabled ? PowerSaving.Enabled : PowerSaving.Disabled;
                        }
                        finally { match?.Dispose(); }
                    }
                }
            }
            catch (UnauthorizedAccessException) { return PowerSaving.NeedsAdmin; }
            catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.AccessDenied) { return PowerSaving.NeedsAdmin; }
            catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.InvalidClass) { return PowerSaving.Unsupported; }
            catch (Exception) { return PowerSaving.Unknown; }
        }

        // The elevated worker discovers the adapters again. The user's choice
        // cannot follow a list index to a different adapter after a hot-plug.
        internal static async Task<RepairResult> ApplyAsync(Func<string, bool> consume, bool enable)
        {
            return Apply(await RadioIdsAsync(), consume, Access, enable);
        }

        internal static RepairResult Apply(string[] ids, Func<string, bool> consume,
            Func<string, bool?, PowerSaving> access, bool enable = false)
        {
            var desired = enable ? PowerSaving.Enabled : PowerSaving.Disabled;
            foreach (var id in ids)
            {
                if (!consume(id)) continue;
                var state = access(id, null);
                if (state == desired) return RepairResult.Success;
                if (state == PowerSaving.Unsupported) return RepairResult.Unavailable;
                if (state != PowerSaving.Enabled && state != PowerSaving.Disabled) return RepairResult.Failed;
                var before = access(id, enable);
                if (before == PowerSaving.Unsupported) return RepairResult.Unavailable;
                return access(id, null) == desired ? RepairResult.Success : RepairResult.Failed;
            }
            return RepairResult.Unavailable;
        }
    }
}
