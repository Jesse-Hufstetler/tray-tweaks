using System.Runtime.InteropServices;

namespace TrayTweaks.Audio;

/// <summary>
/// The Windows master volume of the default playback device, through Core Audio's endpoint volume.
/// Setting it this way is silent: the ding Windows plays when the volume flyout's slider is released
/// comes from the flyout, not from the volume itself. Every call looks the device up again, so a
/// change of default device is followed. Failures (no device, no audio service) read as null / false.
/// </summary>
public static class MasterVolume
{
    /// <summary>Volume from 0 to 100, or null when there is no playback device.</summary>
    public static int? Get()
    {
        try
        {
            var endpoint = Endpoint();
            endpoint.GetMasterVolumeLevelScalar(out var level);
            return (int)Math.Round(level * 100);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return null;
        }
    }

    public static bool Set(int percent)
    {
        try
        {
            var level = Math.Clamp(percent, 0, 100) / 100f;
            Endpoint().SetMasterVolumeLevelScalar(level, Guid.Empty);
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return false;
        }
    }

    /// <summary>Changes the volume by a number of percentage points and returns the new volume.</summary>
    public static int? Change(int delta) =>
        Get() is { } now && Set(now + delta) ? Math.Clamp(now + delta, 0, 100) : null;

    public static bool? IsMuted()
    {
        try
        {
            Endpoint().GetMute(out var muted);
            return muted;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return null;
        }
    }

    public static bool SetMuted(bool muted)
    {
        try
        {
            Endpoint().SetMute(muted, Guid.Empty);
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return false;
        }
    }

    static IAudioEndpointVolume Endpoint()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device);
        var id = typeof(IAudioEndpointVolume).GUID;
        device.Activate(ref id, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var endpoint);
        return (IAudioEndpointVolume)endpoint;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object endpoint);
    }

    // Only the methods up to GetMute are used, but the vtable order must be complete up to there.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr notify);
        int UnregisterControlChangeNotify(IntPtr notify);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float decibels, ref Guid context);
        int SetMasterVolumeLevelScalar(float level, [MarshalAs(UnmanagedType.LPStruct)] Guid context);
        int GetMasterVolumeLevel(out float decibels);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channel, float decibels, ref Guid context);
        int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        int GetChannelVolumeLevel(uint channel, out float decibels);
        int GetChannelVolumeLevelScalar(uint channel, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, [MarshalAs(UnmanagedType.LPStruct)] Guid context);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
