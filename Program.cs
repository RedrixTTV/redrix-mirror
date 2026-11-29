using System.Threading;
using System.Windows.Forms;

namespace RedrixMirror;

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    // Named objects for single-instance handling (mutex) + signal to show Settings in the running instance.
    internal const string ShowSettingsEvent = "RedrixMirror.ShowSettings.Event";
    private const string MutexName = "RedrixMirror.SingleInstance.Mutex";

    [STAThread]
    private static void Main()
    {
        // Single instance: if a copy is already running, just ask it to open Settings and exit.
        // This prevents duplicate tray icons and two engines fighting over the same output.
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            try { EventWaitHandle.OpenExisting(ShowSettingsEvent).Set(); } catch { }
            return;
        }

        // Per-Monitor-V2 set programmatically (more reliable than the manifest on .NET) -
        // otherwise Windows scaling distorts full-screen coordinates and sizes.
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // Colour mode before any window exists: the framework follows the Windows light/dark
        // setting (where the runtime can) for the native bits we cannot paint - combo box
        // drop-downs, spin buttons, scroll bars - while Theme/Controls paint the rest.
        Theme.TryFrameworkColorMode();
        Theme.Init();
        Application.Run(new TrayContext(Environment.GetCommandLineArgs()));
        GC.KeepAlive(mutex);  // keep the mutex alive until the app exits
    }
}
