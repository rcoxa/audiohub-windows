using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;
using System.IO;

namespace AudioHub
{
    internal static class BluetoothShare
    {
        // Audio and file transfer have different Bluetooth service IDs. Only accept
        // a paired Classic Bluetooth device with the exact same Windows container.
        internal static async Task<BluetoothDevice> ResolveAsync(Phone phone, CancellationToken token)
        {
            if (phone?.Container == null || phone.Container == Guid.Empty)
                throw new InvalidOperationException("Windows could not identify the phone. Save the clip on this PC.");
            var devices = await DeviceInformation.FindAllAsync(
                BluetoothDevice.GetDeviceSelectorFromPairingState(true),
                new[] { "System.Devices.Aep.ContainerId" }, DeviceInformationKind.AssociationEndpoint).AsTask(token);
            var matches = devices.Where(d => d.Properties.TryGetValue("System.Devices.Aep.ContainerId", out var value)
                && value is Guid id && id == phone.Container.Value && d.Pairing.IsPaired).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException("Could not verify the Bluetooth destination. Refresh the list of phones.");
            var paired = await BluetoothDevice.FromIdAsync(matches[0].Id).AsTask(token);
            if (paired == null) throw new InvalidOperationException("Could not access the paired phone.");
            return paired;
        }

        internal static async Task<RfcommDeviceService> GetServiceAsync(BluetoothDevice device, CancellationToken token)
        {
            var result = await device.GetRfcommServicesForIdAsync(RfcommServiceId.ObexObjectPush).AsTask(token);
            if (result.Error != BluetoothError.Success || result.Services.Count == 0)
                throw new InvalidOperationException("Bluetooth file transfer is unavailable. Save the clip on this PC.");
            var service = result.Services[0];
            foreach (var other in result.Services.Skip(1)) other.Dispose();
            return service;
        }

        // A null recording performs only the OBEX service handshake for diagnostics.
        public static async Task TransferAsync(Phone phone, byte[] recording, IProgress<int> progress, CancellationToken token)
        {
            using (var paired = await ResolveAsync(phone, token))
            using (var service = await GetServiceAsync(paired, token))
            using (var socket = new StreamSocket())
            {
                await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
                    SocketProtectionLevel.BluetoothEncryptionWithAuthentication).AsTask(token);
                using (var reader = new DataReader(socket.InputStream))
                using (var writer = new DataWriter(socket.OutputStream))
                {
                    reader.ByteOrder = ByteOrder.BigEndian;
                    var client = new ObjectPush(async packet =>
                    {
                        token.ThrowIfCancellationRequested();
                        writer.WriteBytes(packet);
                        if (await writer.StoreAsync().AsTask(token) != packet.Length)
                            throw new IOException("The Bluetooth transfer was interrupted.");
                        if (await reader.LoadAsync(3).AsTask(token) != 3) throw new EndOfStreamException();
                        var status = reader.ReadByte();
                        int length = reader.ReadUInt16();
                        if (length < 3 || length > ObjectPush.MaxPacket) throw new InvalidDataException();
                        var reply = new byte[length];
                        reply[0] = status;
                        reply[1] = (byte)(length >> 8);
                        reply[2] = (byte)length;
                        if (length > 3)
                        {
                            uint size = (uint)(length - 3);
                            if (await reader.LoadAsync(size).AsTask(token) != size) throw new EndOfStreamException();
                            var rest = new byte[size];
                            reader.ReadBytes(rest);
                            System.Buffer.BlockCopy(rest, 0, reply, 3, rest.Length);
                        }
                        return reply;
                    });
                    await client.ConnectAsync();
                    if (recording != null)
                        await client.PutAsync(recording, progress);
                    // The final PUT response already confirms the transfer.
                    try { await client.DisconnectAsync().WaitBriefly(); }
                    catch (Exception) { /* Some receivers close immediately after the final PUT. */ }
                }
            }
        }

        private static async Task WaitBriefly(this Task task)
        {
            if (await Task.WhenAny(task, Task.Delay(1200)) == task) await task;
            else _ = task.ContinueWith(f => { var ignored = f.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }
    }
}
