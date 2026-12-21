using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace AudioHub
{
    // Bluetooth Object Push. A file is only accepted when the final PUT returns Success.
    internal sealed class ObjectPush
    {
        internal const int MaxPacket = 16384;
        private readonly Func<byte[], Task<byte[]>> exchange;
        private byte[] connection = Array.Empty<byte>();
        private int limit;

        public ObjectPush(Func<byte[], Task<byte[]>> exchange) { this.exchange = exchange; }

        private static void AddLength(List<byte> packet, int length)
        {
            packet.Add((byte)(length >> 8));
            packet.Add((byte)length);
        }
        private static void Header(List<byte> packet, byte kind, byte[] content)
        {
            packet.Add(kind);
            AddLength(packet, content.Length + 3);
            packet.AddRange(content);
        }
        private async Task<byte[]> Request(List<byte> packet, byte expected)
        {
            packet[1] = (byte)(packet.Count >> 8);
            packet[2] = (byte)packet.Count;
            var reply = await exchange(packet.ToArray());
            if (reply.Length < 3 || reply.Length != reply[1] * 256 + reply[2])
                throw new InvalidDataException();
            if (reply[0] != expected)
                throw new InvalidOperationException($"The phone did not confirm the transfer (0x{reply[0]:X2}).");
            return reply;
        }

        public async Task ConnectAsync()
        {
            var packet = new List<byte> { 0x80, 0, 0, 0x10, 0 };
            AddLength(packet, MaxPacket);
            var reply = await Request(packet, 0xA0);
            if (reply.Length < 7) throw new InvalidDataException();
            limit = Math.Min(MaxPacket, reply[5] * 256 + reply[6]);
            if (limit < 255) throw new InvalidDataException();
            for (int i = 7; i < reply.Length;)
            {
                int format = reply[i] >> 6;
                if (format < 2 && i + 2 >= reply.Length) throw new InvalidDataException();
                int size = format == 3 ? 5 : format == 2 ? 2 : reply[i + 1] * 256 + reply[i + 2];
                if (size < (format == 2 ? 2 : 3) || i + size > reply.Length) throw new InvalidDataException();
                if (reply[i] == 0xCB)
                {
                    connection = new byte[5];
                    Buffer.BlockCopy(reply, i, connection, 0, 5);
                }
                i += size;
            }
        }

        public async Task PutAsync(byte[] audio, IProgress<int> progress)
        {
            if (limit < 255 || audio == null || audio.Length == 0) throw new InvalidOperationException();
            var name = "AudioHub-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".m4a";
            int offset = 0;
            while (offset < audio.Length)
            {
                var packet = new List<byte>(limit) { 0x02, 0, 0 };
                packet.AddRange(connection);
                if (offset == 0)
                {
                    Header(packet, 0x01, Encoding.BigEndianUnicode.GetBytes(name + "\0"));
                    Header(packet, 0x42, Encoding.ASCII.GetBytes("audio/mp4\0"));
                    packet.Add(0xC3);
                    AddLength(packet, audio.Length >> 16);
                    AddLength(packet, audio.Length);
                }
                int size = Math.Min(limit - packet.Count - 3, audio.Length - offset);
                bool last = offset + size == audio.Length;
                if (last) packet[0] = 0x82;
                packet.Add(last ? (byte)0x49 : (byte)0x48);
                AddLength(packet, size + 3);
                packet.AddRange(new ArraySegment<byte>(audio, offset, size));
                await Request(packet, last ? (byte)0xA0 : (byte)0x90);
                offset += size;
                progress?.Report((int)(offset * 100L / audio.Length));
            }
        }

        public async Task DisconnectAsync()
        {
            var packet = new List<byte> { 0x81, 0, 0 };
            packet.AddRange(connection);
            await Request(packet, 0xA0);
        }
    }
}
