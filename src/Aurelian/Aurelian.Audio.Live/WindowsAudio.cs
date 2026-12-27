using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Aurelian.Audio.Live;

// Minimal Windows SDK bindings. Preserve the COM method order through the last used slot.
// All objects are created, used and released on the output thread.
[SupportedOSPlatform("windows")]
internal static class WindowsAudio
{
    internal const int EventCallback = 0x40000;
    internal const int Silent = 2;

    [DllImport("avrt.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint AvSetMmThreadCharacteristics(string taskName, ref int taskIndex);

    [DllImport("avrt.dll", SetLastError = true)]
    internal static extern bool AvSetMmThreadPriority(nint handle, int priority);

    [DllImport("avrt.dll")]
    internal static extern bool AvRevertMmThreadCharacteristics(nint handle);

    [DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true)]
    private static extern SafeWaitHandle CreateTimer(nint attributes, nint name, int flags, int access);

    internal sealed class RefillTimer : WaitHandle
    {
        public RefillTimer()
        {
            // High-resolution waitable timer, SYNCHRONIZE | TIMER_MODIFY_STATE.
            SafeWaitHandle = CreateTimer(0, 0, 2, 0x100002);
            if (SafeWaitHandle.IsInvalid)
            {
                throw new System.ComponentModel.Win32Exception();
            }
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "SetWaitableTimer", SetLastError = true)]
    internal static extern bool ArmTimer(SafeWaitHandle timer, in long dueTime, int period,
        nint callback, nint context, bool resume);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int state, out nint devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        void Activate(in Guid id, int context, nint parameters, out IAudioClient3 client);
    }

    [ComImport, Guid("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient3
    {
        void Initialize(int mode, int flags, long duration, long period, nint format, nint session);
        void GetBufferSize(out int frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out int frames);
        void IsFormatSupported(int mode, nint format, out nint closest);
        void GetMixFormat(out nint format);
        void GetDevicePeriod(out long normal, out long minimum);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(nint handle);
        void GetService(in Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);

        void IsOffloadCapable(int category, out int capable);
        void SetClientProperties(nint properties);
        void GetBufferSizeLimits(nint format, int events, out long minimum, out long maximum);

        void GetSharedModeEnginePeriod(nint format, out int normal, out int step, out int minimum, out int maximum);
        void GetCurrentSharedModeEnginePeriod(out nint format, out int period);
        void InitializeSharedAudioStream(int flags, int period, nint format, nint session);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IRenderClient
    {
        void GetBuffer(int frames, out nint audio);
        void ReleaseBuffer(int frames, int flags);
    }

    [ComImport, Guid("CD63314F-3FBA-4A1B-812C-EF96358728E7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IClock
    {
        void GetFrequency(out ulong frequency);

        [PreserveSig]
        int GetPosition(out ulong position, out ulong qpc100ns);
    }

    internal static IAudioClient3 OpenDefault()
    {
        var enumerator = (IDeviceEnumerator)new DeviceEnumerator();
        try
        {
            enumerator.GetDefaultAudioEndpoint(0, 1, out var device); // render, multimedia
            try
            {
                device.Activate(typeof(IAudioClient3).GUID, 23, 0, out var client);
                return client;
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }
}
