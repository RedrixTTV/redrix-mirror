using System.Runtime.InteropServices;

namespace RedrixMirror;

/// <summary>Stable monitor metadata for a GDI display (\\.\DISPLAYx).</summary>
internal readonly struct MonitorMeta
{
    public readonly string Friendly;    // EDID-Name, z.B. „AORUS FO32U2P" (leer = unbekannt)
    public readonly string DevicePath;  // stable device path \\?\DISPLAY#...#{guid} (empty = unknown)
    public MonitorMeta(string friendly, string devicePath) { Friendly = friendly; DevicePath = devicePath; }
}

/// <summary>
/// Returns the "real" monitor names (EDID/manufacturer, e.g. "LG ULTRAGEAR", "Elgato 4K X")
/// instead of the bare GDI names (\\.\DISPLAYx), via the Windows CCD API
/// (QueryDisplayConfig + DisplayConfigGetDeviceInfo). Mapping: \\.\DISPLAYx → Friendly-Name +
/// stable monitorDevicePath (so monitor selection survives being replugged).
/// On error the map is empty and the caller falls back to the GDI name.
/// </summary>
internal static class MonitorNames
{
    private const uint QDC_ONLY_ACTIVE_PATHS = 0x00000002;
    private const uint GET_SOURCE_NAME = 1;
    private const uint GET_TARGET_NAME = 2;

    /// <summary>GDI name (\\.\DISPLAYx) -> friendly name (short form, backward compatibility).</summary>
    public static Dictionary<string, string> GetFriendlyNames()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in GetMonitorMeta())
            if (!string.IsNullOrWhiteSpace(kv.Value.Friendly)) map[kv.Key] = kv.Value.Friendly;
        return map;
    }

    /// <summary>
    /// Current refresh rate of a GDI display (\\.\DISPLAYx) in Hz, 0 = unknown.
    /// Used to label the FPS cap sensibly ("target reports 120 Hz") and to bound the mirror -
    /// IDXGIOutput6.Description1 carries no mode frequency.
    /// Note: on a variable-refresh display, Windows reports the MAXIMUM rate of the mode here.
    /// </summary>
    public static int GetRefreshHz(string gdiName)
    {
        if (string.IsNullOrWhiteSpace(gdiName)) return 0;
        try
        {
            var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettings(gdiName, ENUM_CURRENT_SETTINGS, ref dm)) return 0;
            return (int)dm.dmDisplayFrequency;
        }
        catch { return 0; }
    }

    /// <summary>GDI-Name (\\.\DISPLAYx) → {Friendly, DevicePath}.</summary>
    public static Dictionary<string, MonitorMeta> GetMonitorMeta()
    {
        var map = new Dictionary<string, MonitorMeta>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint pathCount, out uint modeCount) != 0)
                return map;
            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0)
                return map;

            for (int i = 0; i < pathCount; i++)
            {
                var src = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
                src.header.type = GET_SOURCE_NAME;
                src.header.size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>();
                src.header.adapterId = paths[i].sourceInfo.adapterId;
                src.header.id = paths[i].sourceInfo.id;
                if (DisplayConfigGetDeviceInfo(ref src) != 0) continue;
                string gdi = src.viewGdiDeviceName;
                if (string.IsNullOrEmpty(gdi)) continue;

                var tgt = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
                tgt.header.type = GET_TARGET_NAME;
                tgt.header.size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>();
                tgt.header.adapterId = paths[i].targetInfo.adapterId;
                tgt.header.id = paths[i].targetInfo.id;
                if (DisplayConfigGetDeviceInfo(ref tgt) != 0) continue;
                string friendly = ToStr(tgt.monitorFriendlyDeviceName);
                string path = ToStr(tgt.monitorDevicePath);
                map[gdi] = new MonitorMeta(friendly, path);
            }
        }
        catch { /* empty = fall back to GDI names */ }
        return map;
    }

    private static string ToStr(ushort[] arr)
    {
        var chars = new char[arr.Length];
        int n = 0;
        foreach (var u in arr) { if (u == 0) break; chars[n++] = (char)u; }
        return new string(chars, 0, n);
    }

    // ── P/Invoke (CCD-API) ────────────────────────────────────────────────
    [StructLayout(LayoutKind.Sequential)] private struct LUID { public uint LowPart; public int HighPart; }
    [StructLayout(LayoutKind.Sequential)] private struct DISPLAYCONFIG_RATIONAL { public uint Numerator; public uint Denominator; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_SOURCE_INFO { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_TARGET_INFO
    {
        public LUID adapterId; public uint id; public uint modeInfoIdx;
        public uint outputTechnology; public uint rotation; public uint scaling;
        public DISPLAYCONFIG_RATIONAL refreshRate; public uint scanLineOrdering;
        public int targetAvailable; public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_INFO { public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo; public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo; public uint flags; }

    // Mode info: the content is not needed, only the correct size (64 bytes) for the array.
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct DISPLAYCONFIG_MODE_INFO { public uint infoType; public uint id; public LUID adapterId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_DEVICE_INFO_HEADER { public uint type; public uint size; public LUID adapterId; public uint id; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_TARGET_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint flags;
        public uint outputTechnology;
        public ushort edidManufactureId;
        public ushort edidProductCodeId;
        public uint connectorInstance;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] public ushort[] monitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)] public ushort[] monitorDevicePath;
    }

    // -- Mode query (only for the refresh rate) ---------------------------
    private const int ENUM_CURRENT_SETTINGS = -1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY;
        public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2;
        public uint dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint numPathArrayElements, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray, ref uint numModeInfoArrayElements, [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray, IntPtr currentTopologyId);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME deviceName);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME deviceName);
}
