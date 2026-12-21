using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;

namespace AudioHub
{
    internal sealed class RemoteEntry
    {
        public string Name { get; }
        public bool Folder { get; }
        public long Length { get; }
        public string Kind => Folder ? Ui.Folder : Ui.FileLabel;
        public string Size => Folder || Length < 0 ? "" : Length.ToString("N0") + " B";
        public RemoteEntry(string name, bool folder, long size) { Name = name; Folder = folder; Length = size; }
    }

    // AHF1 uses big-endian lengths, UTF-8 path components and bounded chunks.
    // Each operation has a new authenticated, encrypted Bluetooth socket.
    internal sealed class FileLink
    {
        private const int Chunk = 32768;
        private static readonly Guid Profile = new Guid("c461aea7-b0ab-44aa-b16a-ff0972d72733");
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly Stream input, output;
        private readonly CancellationToken token;

        internal FileLink(Stream input, Stream output, CancellationToken token)
        {
            this.input = input; this.output = output; this.token = token;
        }

        internal static async Task RunAsync(Phone phone, CancellationToken token, Func<FileLink, Task> action)
        {
            using (var device = await BluetoothShare.ResolveAsync(phone, token))
            {
                var services = await device.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(Profile),
                    BluetoothCacheMode.Uncached).AsTask(token);
                try
                {
                    if (services.Error != BluetoothError.Success || services.Services.Count != 1)
                        throw new InvalidOperationException(Ui.EnableFiles);
                    var service = services.Services[0];
                    using (var socket = new StreamSocket())
                    using (token.Register(() => socket.Dispose()))
                    {
                        await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
                            SocketProtectionLevel.BluetoothEncryptionWithAuthentication).AsTask(token);
                        using (var reader = socket.InputStream.AsStreamForRead(Chunk))
                        using (var writer = socket.OutputStream.AsStreamForWrite(Chunk))
                            await action(new FileLink(reader, writer, token));
                    }
                }
                finally { foreach (var item in services.Services) item.Dispose(); }
            }
        }

        internal static bool Valid(string name) => !string.IsNullOrWhiteSpace(name) && name != "." && name != ".." &&
            name.Length <= 255 && name.IndexOfAny(new[] { '/', '\\' }) < 0 && !name.Any(char.IsControl);

        private async Task Read(byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int n = await input.ReadAsync(buffer, offset, count - offset, token);
                if (n == 0) throw new EndOfStreamException();
                offset += n;
            }
        }

        private async Task<long> Number(int size)
        {
            var data = new byte[size];
            await Read(data, size);
            long value = 0;
            foreach (byte b in data) value = (value << 8) | b;
            return value;
        }

        private static void Add(List<byte> data, int value)
        {
            data.Add((byte)(value >> 8));
            data.Add((byte)value);
        }

        private async Task Ack()
        {
            int code = (int)await Number(1);
            if (code != 0) throw new InvalidOperationException(code == 2 ? Ui.FileExists : Ui.FileDenied);
        }

        private async Task Request(byte op, string[] path)
        {
            if (path.Length > 128 || !path.All(Valid)) throw new InvalidDataException();
            var header = new List<byte> { 65, 72, 70, 49, op };
            Add(header, path.Length);
            foreach (var component in path)
            {
                var bytes = Utf8.GetBytes(component);
                Add(header, bytes.Length);
                header.AddRange(bytes);
            }
            await output.WriteAsync(header.ToArray(), 0, header.Count, token);
            await output.FlushAsync(token);
            await Ack();
        }

        public async Task<RemoteEntry[]> ListAsync(string[] path)
        {
            await Request(1, path);
            long count = await Number(4);
            if (count > 20000) throw new InvalidDataException();
            var entries = new List<RemoteEntry>();
            for (int i = 0; i < count; i++)
            {
                long type = await Number(1);
                int length = (int)await Number(2);
                if (type > 1 || length < 1 || length > 1024) throw new InvalidDataException();
                var bytes = new byte[length];
                await Read(bytes, length);
                var name = Utf8.GetString(bytes);
                long size = await Number(8);
                if (Valid(name)) entries.Add(new RemoteEntry(name, type == 1, size));
            }
            return entries.OrderByDescending(item => item.Folder).ThenBy(item => item.Name).ToArray();
        }

        public async Task DownloadAsync(string[] path, Stream file, IProgress<long> progress)
        {
            await Request(2, path);
            var data = new byte[Chunk];
            long total = 0;
            while (true)
            {
                long size = await Number(4);
                if (size == 0) break;
                if (size > Chunk) throw new InvalidDataException();
                await Read(data, (int)size);
                await file.WriteAsync(data, 0, (int)size, token);
                progress?.Report(total += size);
            }
            await Ack();
        }

        public async Task UploadAsync(string[] path, Stream file, IProgress<long> progress)
        {
            await Request(3, path);
            var data = new byte[Chunk + 4];
            long total = 0;
            while (true)
            {
                int n = await file.ReadAsync(data, 4, Chunk, token);
                data[2] = (byte)(n >> 8);
                data[3] = (byte)n;
                await output.WriteAsync(data, 0, n + 4, token);
                if (n == 0) break;
                progress?.Report(total += n);
            }
            await output.FlushAsync(token);
            await Ack();
        }

        public Task CreateFolderAsync(string[] path) => Request(4, path);
    }
}
