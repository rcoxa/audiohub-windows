using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Media.Capture;
using Windows.Media.Devices;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;

namespace AudioHub
{
    // Bind the capture session to the selected endpoint. Do not fall back to
    // a different microphone if the original one is unplugged.
    internal sealed class VoiceRecorder : IDisposable
    {
        private MediaCapture capture;
        private InMemoryRandomAccessStream buffer;
        public event Action Failed;

        internal static async Task<string> CaptureIdAsync(Endpoint mic)
        {
            if (mic == null || mic.Flow != Flow.Capture)
                throw new InvalidOperationException("Select a microphone before recording.");
            var inputs = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioCaptureSelector());
            var input = inputs.SingleOrDefault(d => d.IsEnabled &&
                d.Id.IndexOf("#" + mic.Id + "#", StringComparison.OrdinalIgnoreCase) >= 0);
            if (input == null)
                throw new InvalidOperationException("The selected microphone is no longer available.");
            return input.Id;
        }

        public async Task StartAsync(Endpoint mic)
        {
            var id = await CaptureIdAsync(mic);
            buffer = new InMemoryRandomAccessStream();
            capture = new MediaCapture();
            capture.Failed += OnFailure;
            try
            {
                await capture.InitializeAsync(new MediaCaptureInitializationSettings
                {
                    StreamingCaptureMode = StreamingCaptureMode.Audio,
                    MediaCategory = MediaCategory.Speech,
                    AudioDeviceId = id
                });
                var encoding = MediaEncodingProfile.CreateM4a(AudioEncodingQuality.Medium);
                await capture.StartRecordToStreamAsync(encoding, buffer);
            }
            catch { Dispose(); throw; }
        }

        private void OnFailure(MediaCapture sender, MediaCaptureFailedEventArgs args) => Failed?.Invoke();

        public async Task<byte[]> StopAsync()
        {
            try
            {
                await capture.StopRecordAsync();
                CloseMic();
                if (buffer.Size == 0 || buffer.Size > 32 * 1024 * 1024)
                    throw new InvalidOperationException("Could not finish recording. Check the microphone and try again.");
                using (var reader = new DataReader(buffer.GetInputStreamAt(0)))
                {
                    var length = (uint)buffer.Size;
                    if (await reader.LoadAsync(length) != length) throw new EndOfStreamException();
                    var bytes = new byte[length];
                    reader.ReadBytes(bytes);
                    return bytes;
                }
            }
            finally { Dispose(); }
        }

        private void CloseMic()
        {
            if (capture == null) return;
            var current = capture;
            capture = null;
            try { current.Failed -= OnFailure; }
            finally { current.Dispose(); }
        }

        public void Dispose()
        {
            try { CloseMic(); }
            finally { buffer?.Dispose(); buffer = null; }
        }
    }
}
