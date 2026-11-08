using System;
using System.Runtime.InteropServices;

namespace MBHelper
{
    /// <summary>Speaker volume and microphone mute through the Windows Core Audio API.</summary>
    static class Audio
    {
        enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }
        const int DEVICE_STATE_ACTIVE = 1;
        const int CLSCTX_ALL = 23;
        static Guid ctx = Guid.Empty;
        static Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, int stateMask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice endpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int Item(int index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
            [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out uint count);
            [PreserveSig] int SetMasterVolumeLevel(float levelDB, ref Guid eventContext);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
            [PreserveSig] int GetMasterVolumeLevel(out float levelDB);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDB, ref Guid eventContext);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
            [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDB);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
            [PreserveSig] int GetVolumeStepInfo(out uint step, out uint stepCount);
            [PreserveSig] int VolumeStepUp(ref Guid eventContext);
            [PreserveSig] int VolumeStepDown(ref Guid eventContext);
            [PreserveSig] int QueryHardwareSupport(out uint mask);
            [PreserveSig] int GetVolumeRange(out float minDB, out float maxDB, out float incrementDB);
        }

        static IMMDeviceEnumerator Enumerator()
        {
            return (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        }

        static IAudioEndpointVolume Volume(IMMDevice dev)
        {
            object o;
            Marshal.ThrowExceptionForHR(dev.Activate(ref IID_IAudioEndpointVolume, CLSCTX_ALL, IntPtr.Zero, out o));
            return (IAudioEndpointVolume)o;
        }

        static IAudioEndpointVolume DefaultSpeaker()
        {
            IMMDevice dev;
            int hr = Enumerator().GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out dev);
            if (hr != 0 || dev == null) return null;
            return Volume(dev);
        }

        /// <summary>Changes speaker volume by deltaPercent (0 = only read). Returns volume 0..100, or -1 when there is no output device.</summary>
        public static int ChangeVolume(int deltaPercent, out bool muted)
        {
            muted = false;
            var v = DefaultSpeaker();
            if (v == null) return -1;
            float level;
            v.GetMasterVolumeLevelScalar(out level);
            v.GetMute(out muted);
            if (deltaPercent != 0)
            {
                // snap to the step grid like the Windows flyout does
                int cur = (int)Math.Round(level * 100);
                int step = Math.Abs(deltaPercent);
                int next = deltaPercent > 0 ? (cur / step + 1) * step : ((cur + step - 1) / step - 1) * step;
                next = Math.Max(0, Math.Min(100, next));
                v.SetMasterVolumeLevelScalar(next / 100f, ref ctx);
                if (muted && deltaPercent > 0) { v.SetMute(false, ref ctx); muted = false; }
                level = next / 100f;
            }
            return (int)Math.Round(level * 100);
        }

        /// <summary>Toggles speaker mute. Returns new mute state.</summary>
        public static bool ToggleSpeakerMute(out int volume)
        {
            volume = -1;
            var v = DefaultSpeaker();
            if (v == null) return false;
            bool muted;
            v.GetMute(out muted);
            v.SetMute(!muted, ref ctx);
            float level;
            v.GetMasterVolumeLevelScalar(out level);
            volume = (int)Math.Round(level * 100);
            return !muted;
        }

        /// <summary>True when every active microphone is muted (false if there are none).</summary>
        public static bool AreMicsMuted()
        {
            int total = 0, muted = 0;
            ForEachMic(delegate (IAudioEndpointVolume v)
            {
                bool m;
                v.GetMute(out m);
                total++;
                if (m) muted++;
            });
            return total > 0 && muted == total;
        }

        /// <summary>Mutes or unmutes all active microphones. Returns the number of devices changed.</summary>
        public static int SetMicsMuted(bool mute)
        {
            int n = 0;
            ForEachMic(delegate (IAudioEndpointVolume v)
            {
                if (v.SetMute(mute, ref ctx) == 0) n++;
            });
            return n;
        }

        delegate void VolAction(IAudioEndpointVolume v);

        static void ForEachMic(VolAction action)
        {
            IMMDeviceCollection col;
            if (Enumerator().EnumAudioEndpoints(EDataFlow.eCapture, DEVICE_STATE_ACTIVE, out col) != 0 || col == null) return;
            int count;
            col.GetCount(out count);
            for (int i = 0; i < count; i++)
            {
                IMMDevice dev;
                if (col.Item(i, out dev) != 0 || dev == null) continue;
                try { action(Volume(dev)); }
                catch (Exception ex) { Log.Write("mic endpoint error: " + ex.Message); }
            }
        }
    }
}
