using Microsoft.Win32;
using Vortice.DXGI;
using static Vortice.DXGI.DXGI;

namespace RedrixMirror;

/// <summary>
/// One graphics adapter as the app sees it. VRAM is the adapter's own dedicated memory, which
/// is 0 for an integrated GPU as well as for a software renderer - so it tells the two apart
/// only together with <see cref="IsSoftware"/>.
/// </summary>
public sealed class GpuAdapterInfo
{
    public int Index { get; init; }
    public string Name { get; init; } = "";
    public ulong VramBytes { get; init; }
    public bool IsSoftware { get; init; }

    /// <summary>"NVIDIA GeForce RTX 4080 (16 GB)", or "... (software renderer)".</summary>
    public string Label
    {
        get
        {
            if (IsSoftware) return $"{Name} (software renderer)";
            double gb = VramBytes / 1073741824.0;
            return gb >= 0.5 ? $"{Name} ({gb:0.#} GB)" : Name;
        }
    }
}

/// <summary>
/// What the output is rendered by, and the two Windows settings that decide how much of that
/// work the GPU is allowed to do: the per-app graphics preference and (in SettingsForm)
/// hardware-accelerated GPU scheduling.
///
/// Everything here is read-only enumeration plus one HKCU value, so none of it needs a running
/// render session or administrator rights.
/// </summary>
public static class GpuInfo
{
    // Microsoft's own PCI vendor ID. Nothing that renders in hardware uses it: it is the
    // Basic Render Driver (no GPU driver installed, or the driver fell over), WARP (the CPU
    // rasteriser) and the Remote Display Adapter. Landing on one of these means every pixel
    // is drawn by the CPU, which is worth saying out loud rather than leaving to be guessed
    // at from a frame rate.
    private const uint MicrosoftVendorId = 0x1414;

    /// <summary>Every adapter DXGI reports, in DXGI's own order (0 = the system's first).</summary>
    public static List<GpuAdapterInfo> Adapters()
    {
        var list = new List<GpuAdapterInfo>();
        IDXGIFactory2? factory = null;
        try
        {
            factory = CreateDXGIFactory2<IDXGIFactory2>(false);
            for (uint a = 0; ; a++)
            {
                if (factory.EnumAdapters1(a, out IDXGIAdapter1? ad).Failure || ad is null) break;
                try
                {
                    var d = ad.Description1;
                    list.Add(new GpuAdapterInfo
                    {
                        Index = (int)a,
                        Name = d.Description ?? "",
                        VramBytes = (ulong)d.DedicatedVideoMemory,
                        IsSoftware = IsSoftwareAdapter((uint)d.VendorId, d.Description ?? ""),
                    });
                }
                finally { ad.Dispose(); }
            }
        }
        catch { /* no DXGI = nothing to report; the caller shows an empty list */ }
        finally { try { factory?.Dispose(); } catch { } }
        return list;
    }

    /// <summary>True for the Basic Render Driver, WARP and the Remote Display Adapter.</summary>
    public static bool IsSoftwareAdapter(uint vendorId, string? description)
    {
        if (vendorId == MicrosoftVendorId) return true;
        string d = description ?? "";
        return d.Contains("Basic Render", StringComparison.OrdinalIgnoreCase)
            || d.Contains("Basic Display", StringComparison.OrdinalIgnoreCase)
            || d.Contains("WARP", StringComparison.OrdinalIgnoreCase);
    }

    // -- Per-app graphics preference (Windows) --------------------------------
    // HKCU\...\DirectX\UserGpuPreferences holds one REG_SZ per executable, named by its full
    // path, with the data "GpuPreference=N;". 0 = let Windows decide, 1 = power saving,
    // 2 = high performance. This is the same list as Settings > System > Display > Graphics,
    // it needs no administrator rights, and it is read when the app next starts.
    private const string GpuPrefKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    private static string ExePath
    {
        get
        {
            try
            {
                // ProcessPath is right for a single-file app. The old fallback, Assembly.Location,
                // is always empty there, and ProcessPath is never null on .NET 9 on Windows.
                return Environment.ProcessPath ?? "";
            }
            catch { return ""; }
        }
    }

    /// <summary>0 = let Windows decide (or unset), 1 = power saving, 2 = high performance.</summary>
    public static int ReadGpuPreference()
    {
        try
        {
            string exe = ExePath;
            if (exe.Length == 0) return 0;
            using var k = Registry.CurrentUser.OpenSubKey(GpuPrefKey);
            if (k?.GetValue(exe) is not string s) return 0;
            int i = s.IndexOf("GpuPreference=", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return 0;
            i += "GpuPreference=".Length;
            int j = i;
            while (j < s.Length && char.IsDigit(s[j])) j++;
            return int.TryParse(s.AsSpan(i, j - i), out int v) && v is >= 0 and <= 2 ? v : 0;
        }
        catch { return 0; }
    }

    /// <summary>Writes the preference for this executable. 0 removes it again. True = written.</summary>
    public static bool WriteGpuPreference(int preference)
    {
        try
        {
            string exe = ExePath;
            if (exe.Length == 0) return false;
            using var k = Registry.CurrentUser.CreateSubKey(GpuPrefKey, writable: true);
            if (k is null) return false;
            if (preference <= 0) { k.DeleteValue(exe, throwOnMissingValue: false); return true; }
            k.SetValue(exe, $"GpuPreference={preference};", RegistryValueKind.String);
            return true;
        }
        catch { return false; }
    }
}
