using System.Runtime.InteropServices;
using System.Text;

namespace RedrixMirror;

/// <summary>A capturable top-level window (for the Settings window picker).</summary>
public sealed class WindowInfo
{
    public IntPtr Hwnd { get; set; }
    public string Title { get; set; } = "";
    public string Exe { get; set; } = "";   // process executable (e.g. "eldenring.exe") = stable identity
    public int Pid { get; set; }

    /// <summary>Display name for drop-downs: "title  (exe)".</summary>
    public string DisplayName =>
        string.IsNullOrWhiteSpace(Exe) ? Title : $"{Title}  ({Exe})";
}

/// <summary>
/// List top-level windows (for the window picker) and resolve a saved selection against the
/// windows that are open RIGHT NOW, by identity rather than by handle.
///
/// Identity = process executable (primary, survives title changes like "Game - Level 2") plus
/// window title (secondary, to tell several windows of the same executable apart). HWNDs are
/// NOT stable across program starts, so exe+title is what gets remembered, not the handle -
/// the same philosophy as the replug-proof monitor selection in <see cref="MirrorEngine.ResolveSelection"/>.
/// </summary>
public static class WindowEnum
{
    /// <summary>Visible, "real" top-level windows (with a title, no tool or ghost windows, and
    /// not our own process). Sorted by title for a stable drop-down list.</summary>
    public static List<WindowInfo> List()
    {
        var result = new List<WindowInfo>();
        uint ownPid = (uint)Environment.ProcessId;

        EnumWindows((hWnd, _) =>
        {
            if (!IsCapturable(hWnd, ownPid, out string title, out int pid, out string exe))
                return true; // keep going

            result.Add(new WindowInfo { Hwnd = hWnd, Title = title, Pid = pid, Exe = exe });
            return true;
        }, IntPtr.Zero);

        result.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    /// <summary>
    /// Resolve a saved (exe, title) against the windows currently open.
    /// Order: same exe + exact title -> same exe + title prefix -> the only exe match ->
    /// exact title (without exe info) -> nothing. Returns (hwnd, "") on a hit, otherwise (Zero, plain-text error).
    /// </summary>
    public static (IntPtr hwnd, string error) Resolve(string exe, string title)
    {
        var wins = List();
        if (wins.Count == 0) return (IntPtr.Zero, "No capturable windows found");

        bool hasExe = !string.IsNullOrWhiteSpace(exe);
        bool hasTitle = !string.IsNullOrWhiteSpace(title);
        if (!hasExe && !hasTitle)
            return (IntPtr.Zero, "No window selected");

        if (hasExe)
        {
            var sameExe = wins.Where(w => string.Equals(w.Exe, exe, StringComparison.OrdinalIgnoreCase)).ToList();
            if (sameExe.Count == 1) return (sameExe[0].Hwnd, "");
            if (sameExe.Count > 1)
            {
                var exact = sameExe.FirstOrDefault(w => string.Equals(w.Title, title, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return (exact.Hwnd, "");
                var prefix = sameExe.FirstOrDefault(w =>
                    hasTitle && w.Title.StartsWith(title, StringComparison.OrdinalIgnoreCase));
                if (prefix != null) return (prefix.Hwnd, "");
                return (sameExe[0].Hwnd, ""); // several of the same exe, no title match -> take the first
            }
        }
        if (hasTitle)
        {
            var byTitle = wins.FirstOrDefault(w => string.Equals(w.Title, title, StringComparison.OrdinalIgnoreCase));
            if (byTitle != null) return (byTitle.Hwnd, "");
        }

        string what = hasTitle ? title : exe;
        return (IntPtr.Zero, $"Window '{what}' not found (is the application running?)");
    }

    // -- Filter: is this a "real", capturable application window? ----------------
    private static bool IsCapturable(IntPtr hWnd, uint ownPid, out string title, out int pid, out string exe)
    {
        title = ""; pid = 0; exe = "";

        if (!IsWindowVisible(hWnd)) return false;

        // Root windows only (no child/popup owner tangle).
        if (GetAncestor(hWnd, GA_ROOT) != hWnd) return false;

        // Drop tool windows (tray helpers and the like).
        long exStyle = (long)GetWindowLongPtr(hWnd, GWL_EXSTYLE);
        if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;

        // Drop DWM-"cloaked" windows (UWP ghosts, other desktops).
        if (IsCloaked(hWnd)) return false;

        // A title has to be present.
        int len = GetWindowTextLength(hWnd);
        if (len <= 0) return false;
        var sb = new StringBuilder(len + 1);
        GetWindowText(hWnd, sb, sb.Capacity);
        title = sb.ToString().Trim();
        if (title.Length == 0) return false;

        // Work out the process; exclude our own (RedrixMirror).
        GetWindowThreadProcessId(hWnd, out uint wpid);
        if (wpid == 0 || wpid == ownPid) return false;
        pid = (int)wpid;
        exe = ProcessExeName(wpid);

        return true;
    }

    private static bool IsCloaked(IntPtr hWnd)
    {
        try
        {
            if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0)
                return cloaked != 0;
        }
        catch { /* DWM attribute not available -> treat as not cloaked */ }
        return false;
    }

    /// <summary>Executable file name of a process (robust even with restricted access:
    /// PROCESS_QUERY_LIMITED_INFORMATION + QueryFullProcessImageName, no MainModule).</summary>
    private static string ProcessExeName(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return "";
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            if (QueryFullProcessImageName(h, 0, sb, ref size) && size > 0)
            {
                string full = sb.ToString(0, size);
                int slash = full.LastIndexOfAny(new[] { '\\', '/' });
                return slash >= 0 ? full[(slash + 1)..] : full;
            }
        }
        catch { /* ignore -> empty exe name */ }
        finally { CloseHandle(h); }
        return "";
    }

    // -- P/Invoke ----------------------------------------------------------------
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private const uint GA_ROOT = 2;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const int DWMWA_CLOAKED = 14;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    // GetWindowLongPtr is the right entry point on x64 (the 32-bit variant is irrelevant, this is x64-only).
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hWnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr hObject);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);
}
