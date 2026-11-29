using System.Runtime.InteropServices;

namespace RedrixMirror;

/// <summary>
/// The WASAPI surface the audio bridge needs, and nothing else.
///
/// Hand-written rather than taken from a library because the one call that matters here -
/// per-process loopback capture - is not in any of them. ActivateAudioInterfaceAsync with
/// AUDIOCLIENT_ACTIVATION_PARAMS is how Windows lets an application capture the audio that
/// ANOTHER process is rendering, without a virtual cable and without touching the hardware
/// path. It arrived in Windows 10 2004 (build 19041).
///
/// A COM interface declared here must list EVERY method, in vtable order, up to the last one
/// actually used - the runtime calls by slot index, not by name, so a missing or reordered
/// method does not fail to compile, it calls the wrong function. Each interface below is in
/// the order given by the SDK headers, with the unused tail left off.
/// </summary>
internal static class Wasapi
{
    // -- Constants ---------------------------------------------------------
    public const int AUDCLNT_SHAREMODE_SHARED = 0;

    public const uint AUDCLNT_STREAMFLAGS_CROSSPROCESS      = 0x00010000;
    public const uint AUDCLNT_STREAMFLAGS_LOOPBACK          = 0x00020000;
    public const uint AUDCLNT_STREAMFLAGS_EVENTCALLBACK     = 0x00040000;
    public const uint AUDCLNT_STREAMFLAGS_NOPERSIST         = 0x00080000;
    // These two together are what let the render client be initialised with the CAPTURE's
    // format even when the endpoint's own mix format differs: Windows inserts the sample rate
    // and channel conversion itself, which is a resampler this app then does not have to own.
    public const uint AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM    = 0x80000000;
    public const uint AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY = 0x08000000;

    public const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x2;

    public const int DEVICE_STATE_ACTIVE = 0x1;
    public const int eRender = 0;
    public const int eConsole = 0;

    public const int WAVE_FORMAT_PCM = 1;
    public const int WAVE_FORMAT_IEEE_FLOAT = 3;
    public const int WAVE_FORMAT_EXTENSIBLE = 0xFFFE;

    public const int AUDCLNT_E_DEVICE_INVALIDATED = unchecked((int)0x88890004);
    public const int AUDCLNT_S_BUFFER_EMPTY = 0x08890001;

    /// <summary>The pseudo-device that per-process loopback is activated on.</summary>
    public const string VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK = "VAD\\Process_Loopback";

    public const int AUDIOCLIENT_ACTIVATION_TYPE_DEFAULT = 0;
    public const int AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK = 1;
    public const int PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE = 0;
    public const int PROCESS_LOOPBACK_MODE_EXCLUDE_TARGET_PROCESS_TREE = 1;

    public const int VT_BLOB = 65;
    public const int VT_LPWSTR = 31;

    public static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    public static readonly Guid IID_IAudioCaptureClient = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
    public static readonly Guid IID_IAudioRenderClient = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");

    // PKEY_Device_FriendlyName
    public static readonly PropertyKey PKEY_Device_FriendlyName =
        new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);

    // -- Structures --------------------------------------------------------

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey
    {
        public Guid fmtid;
        public int pid;
        public PropertyKey(Guid g, int p) { fmtid = g; pid = p; }
    }

    /// <summary>
    /// AUDIOCLIENT_ACTIVATION_PARAMS. The union only ever holds the process-loopback member
    /// here, so it is flattened: activation type, then the target PID, then the mode.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct AudioClientActivationParams
    {
        public int ActivationType;
        public uint TargetProcessId;
        public int ProcessLoopbackMode;
    }

    /// <summary>
    /// A PROPVARIANT holding a VT_BLOB, which is how the activation parameters are handed to
    /// ActivateAudioInterfaceAsync. The explicit offsets are the x64 layout: the union starts
    /// at 8, and a BLOB is { ULONG cbSize; BYTE* pBlobData; } within it.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct PropVariantBlob
    {
        [FieldOffset(0)]  public ushort vt;
        [FieldOffset(8)]  public int cbSize;
        [FieldOffset(16)] public IntPtr pBlobData;
    }

    /// <summary>
    /// Only the string case is read, but the struct still has to be the full size of a
    /// PROPVARIANT: 24 bytes on x64, being an 8-byte header and a 16-byte union. Declaring it
    /// any smaller means the callee writes past the end of it.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct PropVariantString
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pwszVal;
    }

    // -- Interfaces --------------------------------------------------------

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
                                   [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariantString value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariantString value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint streamFlags, long hnsBufferDuration,
                                     long hnsPeriodicity, IntPtr format, IntPtr audioSessionGuid);
        [PreserveSig] int GetBufferSize(out uint numBufferFrames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint numPaddingFrames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
        [PreserveSig] int GetMixFormat(out IntPtr deviceFormat);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr eventHandle);
        [PreserveSig] int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint numFrames, out uint flags,
                                    out long devicePosition, out long qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint numFrames);
        [PreserveSig] int GetNextPacketSize(out uint numFrames);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint numFrames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(uint numFrames, uint flags);
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivateAudioInterfaceAsyncOperation
    {
        [PreserveSig] int GetActivateResult(out int activateResult,
                                            [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivateAudioInterfaceCompletionHandler
    {
        [PreserveSig] int ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    public class MMDeviceEnumerator { }

    // -- Entry points ------------------------------------------------------

    [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = true)]
    public static extern int ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation operation);

    [DllImport("ole32.dll")] public static extern void CoTaskMemFree(IntPtr ptr);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr CreateEventW(IntPtr attrs, bool manualReset, bool initialState,
                                             [MarshalAs(UnmanagedType.LPWStr)] string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool SetEvent(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr handle);

    public const uint WAIT_OBJECT_0 = 0;
    public const uint WAIT_TIMEOUT = 258;

    // -- Helpers -----------------------------------------------------------

    /// <summary>Read a WAVEFORMATEX out of unmanaged memory, with its trailing cbSize bytes.</summary>
    public static WaveFormatEx ReadFormat(IntPtr p) => Marshal.PtrToStructure<WaveFormatEx>(p);

    /// <summary>
    /// Copy a WAVEFORMATEX (plus whatever extra bytes cbSize claims) into fresh unmanaged
    /// memory. The extra matters: an endpoint's mix format is almost always
    /// WAVE_FORMAT_EXTENSIBLE, whose channel mask and sub-format live in those bytes, and a
    /// copy that drops them is a different format from the one that was offered.
    /// </summary>
    public static IntPtr CloneFormat(IntPtr src)
    {
        var wfx = ReadFormat(src);
        int total = Marshal.SizeOf<WaveFormatEx>() + wfx.cbSize;
        byte[] tmp = new byte[total];
        Marshal.Copy(src, tmp, 0, total);
        IntPtr dst = Marshal.AllocHGlobal(total);
        Marshal.Copy(tmp, 0, dst, total);
        return dst;
    }

    public static string Describe(WaveFormatEx f) =>
        $"{f.nSamplesPerSec} Hz, {f.nChannels} ch, {f.wBitsPerSample}-bit "
        + (f.wFormatTag == WAVE_FORMAT_IEEE_FLOAT ? "float"
         : f.wFormatTag == WAVE_FORMAT_EXTENSIBLE ? "extensible" : "PCM");
}
