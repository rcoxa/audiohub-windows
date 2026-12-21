using System;
using System.Runtime.InteropServices;

namespace AudioHub
{
    // Endpoint controls and scalar peak readings only. No capture or playback stream.
    internal sealed class Volume : IDisposable
    {
        private IAudioEndpointVolume volume;
        private IAudioMeterInformation meter;
        public string Id { get; }
        private Guid context = Guid.NewGuid();

        public Volume(string id)
        {
            Id = id;
            var all = Outputs.Create();
            IMMDevice device = null;
            try
            {
                all.GetDevice(id, out device);
                volume = Outputs.Activate<IAudioEndpointVolume>(device);
                try { meter = Outputs.Activate<IAudioMeterInformation>(device); }
                catch (COMException) { /* Some devices have no meter. */ }
            }
            catch { Dispose(); throw; }
            finally { Outputs.Release(device); Outputs.Release(all); }
        }

        public float Peak
        {
            get
            {
                if (meter == null) return -1;
                meter.GetPeakValue(out float peak);
                return peak;
            }
        }
        public int Percent
        {
            get { volume.GetMasterVolumeLevelScalar(out float level); return (int)Math.Round(level * 100); }
            set { volume.SetMasterVolumeLevelScalar(Math.Min(100, Math.Max(0, value)) / 100f, ref context); }
        }
        public bool Muted
        {
            get { volume.GetMute(out bool muted); return muted; }
            set { volume.SetMute(value, ref context); }
        }

        public void Dispose()
        {
            Outputs.Release(meter);
            Outputs.Release(volume);
            meter = null;
            volume = null;
        }
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioMeterInformation
    {
        void GetPeakValue(out float value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify();
        void UnregisterControlChangeNotify();
        void GetChannelCount();
        void SetMasterVolumeLevel();
        void SetMasterVolumeLevelScalar(float level, ref Guid context);
        void GetMasterVolumeLevel();
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel();
        void SetChannelVolumeLevelScalar();
        void GetChannelVolumeLevel();
        void GetChannelVolumeLevelScalar();
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
