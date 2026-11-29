using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace RedrixMirror;

/// <summary>What the tray icon's colour is reporting.</summary>
internal enum MirrorState
{
    /// <summary>Not mirroring - red.</summary>
    Stopped,
    /// <summary>Mirroring is on, but nothing is reaching the target yet - orange. A session
    /// that has just started, or one recovering from a lost capture source.</summary>
    Starting,
    /// <summary>Mirroring, with frames being presented - green.</summary>
    Mirroring,
}

/// <summary>
/// Loads the embedded app icons. The artwork is the same two-window mark in all of them; only
/// the colour differs, which is what carries the mirroring state in the tray. Falls back to
/// the system icon if a resource is missing.
/// </summary>
internal static class AppIcon
{
    public static Icon Load(bool small = true) => LoadNamed("app.ico", small);

    /// <summary>Tray status icon: red stopped, orange starting, green mirroring.</summary>
    public static Icon LoadStatus(MirrorState state) => LoadNamed(state switch
    {
        MirrorState.Mirroring => "app_run.ico",
        MirrorState.Starting  => "app_warn.ico",
        _                     => "app_idle.ico",
    }, small: true);

    private static Icon LoadNamed(string resource, bool small)
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            if (s != null)
                return small ? new Icon(s, SystemInformation.SmallIconSize) : new Icon(s, 256, 256);
        }
        catch { }
        return (Icon)SystemIcons.Application.Clone();
    }
}
