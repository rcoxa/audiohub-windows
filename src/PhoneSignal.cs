using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AudioHub
{
    internal enum Signal { Unknown, Quiet, Muted, Playing }

    // The output meter mixes every app. Look only at a uniquely matching
    // Bluetooth sink session on the selected output. No stream is opened.
    internal sealed class PhoneSignal : IDisposable
    {
        private object session;
        private string output, phone;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private long lastSound = -1, nextLookup, connectedAt;
        public Signal State { get; private set; }

        internal static bool Matches(string label, string name)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(label)) return false;
            string sink = name + " A2DP SNK";
            return label.Equals(sink, StringComparison.OrdinalIgnoreCase) ||
                label.EndsWith("(" + sink + ")", StringComparison.OrdinalIgnoreCase);
        }

        public void Select(string outputId, string phoneName)
        {
            if (output == outputId && phone == phoneName) return;
            Clear();
            output = outputId;
            phone = phoneName;
            nextLookup = 0;
        }

        private void Find()
        {
            var devices = Outputs.Create();
            IMMDevice endpoint = null;
            IAudioSessionManager2 manager = null;
            IAudioSessionEnumerator sessions = null;
            try
            {
                devices.GetDevice(output, out endpoint);
                manager = Outputs.Activate<IAudioSessionManager2>(endpoint);
                manager.GetSessionEnumerator(out sessions);
                sessions.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    sessions.GetSession(i, out object item);
                    try
                    {
                        var control = (IAudioSessionControl)item;
                        control.GetState(out int state);
                        if (state != 1) continue; // AudioSessionStateActive
                        control.GetDisplayName(out string name);
                        if (!Matches(name, phone)) continue;
                        if (session != null) { Clear(); return; }
                        session = item;
                        item = null;
                        connectedAt = clock.ElapsedMilliseconds;
                    }
                    finally { Outputs.Release(item); }
                }
            }
            finally
            {
                Outputs.Release(sessions);
                Outputs.Release(manager);
                Outputs.Release(endpoint);
                Outputs.Release(devices);
            }
        }

        internal static Signal Classify(bool muted, long elapsed, long sincePeak)
        {
            if (muted) return Signal.Muted;
            if (sincePeak >= 0 && sincePeak < 3000) return Signal.Playing;
            return elapsed < 3000 ? Signal.Unknown : Signal.Quiet;
        }

        public void Sample()
        {
            if (phone == null || output == null) return;
            long now = clock.ElapsedMilliseconds;
            try
            {
                if (now >= nextLookup)
                {
                    nextLookup = now + 1500;
                    if (session != null)
                    {
                        ((IAudioSessionControl)session).GetState(out int state);
                        if (state != 1) Clear();
                    }
                    if (session == null) Find();
                }
                if (session == null) return;
                ((IAudioMeterInformation)session).GetPeakValue(out float peak);
                if (peak > .00001f) lastSound = now;
                var level = (ISimpleAudioVolume)session;
                level.GetMasterVolume(out float value);
                level.GetMute(out bool muted);
                State = Classify(muted || value <= 0, now - connectedAt, lastSound < 0 ? -1 : now - lastSound);
            }
            catch (Exception) { Clear(); } // A device may disappear or lack a session meter.
        }

        private void Clear()
        {
            Outputs.Release(session);
            session = null;
            lastSound = -1;
            State = Signal.Unknown;
        }

        public void Dispose() => Select(null, null);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionManager2
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISimpleAudioVolume
    {
        void SetMasterVolume();
        void GetMasterVolume(out float value);
        void SetMute();
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
