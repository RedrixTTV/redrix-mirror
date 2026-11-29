using System.Runtime.InteropServices;

namespace RedrixMirror;

/// <summary>
/// Minimal Win32 window (no WinForms/WPF): borderless, topmost and covering one display
/// exactly, which is the only shape either remaining output mode needs. Provides the HWND for
/// the DXGI swap chain and pumps the message loop.
/// </summary>
public sealed class Win32Window
{
    public IntPtr Hwnd { get; private set; }
    public bool Running { get; private set; } = true;

    // Window class WndProc: registered ONCE per process, with the function pointer pointing at a
    // STATIC delegate that is rooted in a static field for the whole process lifetime, so the GC
    // can never collect it. Two previously latent crash causes are gone with it (fix in v1.3.1):
    //  (1) the delegate used to be an INSTANCE field, so window and delegate formed a
    //      self-referential, collectable cycle; if it was collected mid-DispatchMessage (the JIT
    //      keeps "this" alive no longer than needed), Windows called a dead delegate and the CLR
    //      FailFast-ed with "callback on a garbage collected delegate" - a hard process death with
    //      NO log line.
    //  (2) RegisterClassEx was retried for every window and silently failed from the second one on
    //      (the class already exists), so ALL windows shared the FIRST window's delegate; once that
    //      instance ended after a reinit, the class pointer dangled for every later window.
    // Solution: one process-wide static WndProc that dispatches by HWND to the right window
    // instance (an unknown HWND goes to DefWindowProc, so nothing is ever called on something dead).
    private static readonly WndProcDelegate s_wndProc = StaticWndProc;
    private static readonly object s_lock = new();
    private static readonly Dictionary<IntPtr, Win32Window> s_windows = new();
    private static bool s_classRegistered;
    private const string ClassName = "RedrixMirrorWindowClass";

    // -- Cursor lock (cursor_block) --------------------------------------
    // Keeps the cursor out of the target display's rectangle, so it cannot be lost into a
    // capture card. Four volatile ints rather than a RECT struct: they are written by the
    // render thread and read by the lock thread, and a struct assignment is not atomic.
    private volatile int _blkL, _blkT, _blkR, _blkB;
    private Thread? _blockThread;
    private ManualResetEventSlim? _blockStop;

    public Win32Window(string title, int x, int y, int width, int height)
    {
        // Register the class only ONCE per process (static WndProc, see the field comment above).
        lock (s_lock)
        {
            if (!s_classRegistered)
            {
                var wc = new WNDCLASSEX
                {
                    cbSize = Marshal.SizeOf<WNDCLASSEX>(),
                    style = 0x0002 | 0x0001, // CS_HREDRAW | CS_VREDRAW
                    lpfnWndProc = Marshal.GetFunctionPointerForDelegate(s_wndProc),
                    hInstance = GetModuleHandle(null),
                    hCursor = LoadCursor(IntPtr.Zero, 32512), // IDC_ARROW
                    hbrBackground = IntPtr.Zero,
                    lpszClassName = ClassName,
                };
                RegisterClassEx(ref wc);
                s_classRegistered = true;
            }
        }

        // WS_POPUP: no border, no caption, nothing to subtract from the target display, so the
        // window covers the output exactly.
        uint style = 0x80000000; // WS_POPUP
        // WS_EX_NOACTIVATE is the important one. Without it, creating and showing a topmost
        // window ACTIVATES it - so starting the mirror, or rebuilding it after a reinit, takes
        // focus away from whatever is running on the source display. A full-screen game losing
        // focus is not a small event: it can drop out of its own full-screen presentation path,
        // or minimise outright. That alone looks exactly like "harsh frame drops when the
        // mirror is on". The cost is that the window can no longer take keyboard focus, so the
        // Escape key below never reaches it - stopping is done from the tray icon instead.
        uint exStyle = 0x00000008u   // WS_EX_TOPMOST
                     | 0x08000000u; // WS_EX_NOACTIVATE

        Hwnd = CreateWindowEx(
            exStyle, ClassName, title, style,
            x, y, width, height,
            IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
        if (Hwnd != IntPtr.Zero) { lock (s_lock) s_windows[Hwnd] = this; }

        // No show/hide animation. By default Windows fades a new top-level window in and out,
        // which is dwm.exe compositing extra frames on the GPU driving the capture card every
        // time the mirror starts, stops or recovers - and a visible fade on the stream. Set
        // before the window is shown, so the very first appearance is instant too. Best effort:
        // if it is refused, the window simply animates as before.
        if (Hwnd != IntPtr.Zero)
        {
            int on = 1;
            try { DwmSetWindowAttribute(Hwnd, 3 /*DWMWA_TRANSITIONS_FORCEDISABLED*/, ref on, sizeof(int)); }
            catch { }
        }

        ShowWindow(Hwnd, 4 /*SW_SHOWNOACTIVATE*/);
        UpdateWindow(Hwnd);
    }

    /// <summary>Process all pending messages without blocking.</summary>
    public void PumpMessages()
    {
        while (PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1 /*PM_REMOVE*/))
        {
            if (msg.message == 0x0012 /*WM_QUIT*/) { Running = false; break; }
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
    }

    /// <summary>
    /// Destroy the window explicitly. Needed for the reinit BETWEEN render sessions: the render
    /// thread does NOT end there (it rebuilds the chain), so the old HWND would otherwise stay on
    /// the target display as a topmost ghost window while the new one opens behind it.
    /// Must run on the creating thread (= the render thread).
    /// </summary>
    public void Destroy()
    {
        DisableCursorBlock();
        var h = Hwnd;
        Hwnd = IntPtr.Zero;
        if (h != IntPtr.Zero)
        {
            lock (s_lock) s_windows.Remove(h);
            DestroyWindow(h); // synchronous -> WM_DESTROY -> PostQuitMessage(0)
        }
        // Drain the WM_QUIT posted by WM_DESTROY (and any remaining messages) on this thread,
        // otherwise it would end the fresh session immediately at the next PumpMessages.
        while (PeekMessage(out _, IntPtr.Zero, 0, 0, 1 /*PM_REMOVE*/)) { }
        Running = false;
    }

    /// <summary>
    /// Keep the cursor out of the rectangle (l,t,r,b in screen coordinates).
    ///
    /// This used to be a WH_MOUSE_LL hook, and that was expensive in a way that does not show
    /// up in this process's own CPU time. A low-level mouse hook is GLOBAL: Windows marshals
    /// every mouse event, from every application, into this process, waits for the callback to
    /// return, and only then lets the event continue to whoever it was for. A 1000 Hz gaming
    /// mouse therefore meant a thousand cross-process round trips a second, each one holding up
    /// the input of the game being mirrored. Hooks like that are the usual reason an overlay or
    /// a peripheral utility is blamed for input lag and micro-stutter.
    ///
    /// Polling the cursor position instead costs one syscall per tick on a dedicated
    /// below-normal thread - about 100 a second against the mouse's 1000 - and blocks nothing
    /// system-wide. The trade is that the cursor can now stray onto the target display for up
    /// to one tick before it is pushed back out, rather than being stopped at the boundary.
    /// </summary>
    public void EnableCursorBlock(int l, int t, int r, int b)
    {
        _blkL = l; _blkT = t; _blkR = r; _blkB = b;
        if (_blockThread != null) return;

        _blockStop = new ManualResetEventSlim(false, 0);
        _blockThread = new Thread(CursorBlockLoop)
        {
            IsBackground = true,
            Name = "MirrorCursorLock",
            // Below normal on purpose: keeping the mouse off a second display must never be
            // worth taking a time slice from the game. If the system is saturated the cursor
            // just takes a little longer to be pushed back.
            Priority = ThreadPriority.BelowNormal,
        };
        _blockThread.Start();
    }

    public void DisableCursorBlock()
    {
        var t = _blockThread;
        _blockThread = null;
        if (t != null)
        {
            try { _blockStop?.Set(); } catch { }
            if (Thread.CurrentThread != t) t.Join(1000);
        }
        try { _blockStop?.Dispose(); } catch { }
        _blockStop = null;
    }

    private void CursorBlockLoop()
    {
        var stop = _blockStop;
        if (stop is null) return;

        POINT last = default;
        bool stuck = false;   // the last push did not get the cursor out: stop fighting
        int waitMs = FastPollMs;

        // Wait rather than sleep, so stopping is immediate instead of up to a tick late.
        while (!stop.Wait(waitMs))
        {
            int l = _blkL, t = _blkT, r = _blkR, b = _blkB;

            // Most of the time a game is running, the cursor cannot reach the capture card at
            // all: the game has hidden it, or confined it to its own window. Looking a hundred
            // times a second then is a hundred pointless wake-ups a second on the CPU the game
            // is using. Look ten times a second instead until it can reach it again - which,
            // when it happens (alt-tab, a menu), costs at most a tenth of a second before the
            // fast checks resume.
            if (!CursorCanReach(l, t, r, b)) { waitMs = SlowPollMs; continue; }
            waitMs = FastPollMs;

            if (!GetCursorPos(out POINT p)) continue;

            if (p.X < l || p.X >= r || p.Y < t || p.Y >= b) { stuck = false; last = p; continue; }

            // Inside the blocked display. Only act when the cursor has actually MOVED since
            // the last look. This is the whole difference between polling and the old hook:
            // a hook only ran on real mouse events, while a poll that acts on position alone
            // will re-push a stationary cursor a hundred times a second, for as long as it
            // sits there. Every one of those is a SetCursorPos, which injects a mouse event
            // into the system - a continuous synthetic input storm that other applications,
            // games above all, have to process.
            if (stuck && p.X == last.X && p.Y == last.Y) continue;
            last = p;

            if (!TryPushOut(p, l, t, r, b, out POINT target)) { stuck = true; continue; }
            SetCursorPos(target.X, target.Y);

            // Did it take? If Windows put the cursor straight back - which it does when the
            // destination is not on any display - then there is nowhere to push it to, and
            // repeating the attempt forever is exactly the storm described above.
            if (GetCursorPos(out POINT after)
                && after.X >= l && after.X < r && after.Y >= t && after.Y < b)
            {
                stuck = true;
                last = after;
            }
        }
    }

    /// <summary>
    /// Nearest edge the cursor can actually be pushed to. "Nearest" is not enough on its own:
    /// the obvious destination, one pixel outside the blocked display, is frequently not on
    /// ANY display - a capture card is usually the last monitor in the layout, so just past
    /// its right edge is off the desktop entirely. Windows then clamps the cursor straight
    /// back inside, and a naive loop pushes again, and again. So every candidate is checked
    /// against the actual monitor layout and only a real one is used.
    /// </summary>
    private static bool TryPushOut(POINT p, int l, int t, int r, int b, out POINT target)
    {
        // How far inside each edge the cursor is. Plain scalars and no array: this runs on a
        // timer while the cursor is over the blocked display, and the whole point of the
        // exercise is to cost nothing.
        int dL = p.X - l, dR = r - p.X, dT = p.Y - t, dB = b - p.Y;

        // Try the edges closest first, so the cursor moves as little as it has to.
        for (int pass = 0; pass < 4; pass++)
        {
            int min = int.MaxValue, pick = -1;
            if (dL >= 0 && dL < min) { min = dL; pick = 0; }
            if (dR >= 0 && dR < min) { min = dR; pick = 1; }
            if (dT >= 0 && dT < min) { min = dT; pick = 2; }
            if (dB >= 0 && dB < min) { min = dB; pick = 3; }
            if (pick < 0) break;

            POINT c;
            switch (pick)
            {
                case 0:  c = new POINT { X = l - 1, Y = p.Y };   dL = -1; break;
                case 1:  c = new POINT { X = r,     Y = p.Y };   dR = -1; break;
                case 2:  c = new POINT { X = p.X,   Y = t - 1 }; dT = -1; break;
                default: c = new POINT { X = p.X,   Y = b };     dB = -1; break;
            }

            // MONITOR_DEFAULTTONULL (0): null means that point is not on any display at all.
            if (MonitorFromPoint(c, 0) != IntPtr.Zero) { target = c; return true; }
        }

        target = default;
        return false;
    }

    // Process-wide dispatcher: finds the instance for the HWND and passes the message on. An
    // unknown HWND (e.g. a leftover message after Destroy) goes to DefWindowProc, never to something dead.
    private static IntPtr StaticWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        Win32Window? self;
        lock (s_lock) s_windows.TryGetValue(hWnd, out self);
        return self != null
            ? self.InstanceWndProc(hWnd, msg, wParam, lParam)
            : DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private IntPtr InstanceWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case 0x0010: // WM_CLOSE
                Running = false;
                DestroyWindow(hWnd);
                return IntPtr.Zero;
            case 0x0002: // WM_DESTROY
                Running = false;
                lock (s_lock) s_windows.Remove(hWnd);
                DisableCursorBlock();
                PostQuitMessage(0);
                return IntPtr.Zero;
        }
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    // -- P/Invoke ---------------------------------------------------------
    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int FastPollMs = 10, SlowPollMs = 100;

    [StructLayout(LayoutKind.Sequential)]
    private struct CLIPRECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public POINT pt; }

    private const int CURSOR_SHOWING = 0x1;

    [DllImport("user32.dll")] private static extern bool GetClipCursor(out CLIPRECT rect);
    [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CURSORINFO info);

    /// <summary>
    /// False when the cursor cannot get onto the blocked display: hidden (a game holding the
    /// mouse), or confined by ClipCursor to a rectangle that does not touch it. Any doubt -
    /// a call that fails - answers true, so the fast checks are never skipped by mistake.
    /// </summary>
    private static bool CursorCanReach(int l, int t, int r, int b)
    {
        var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        if (GetCursorInfo(ref ci) && (ci.flags & CURSOR_SHOWING) == 0) return false;

        if (GetClipCursor(out CLIPRECT c)
            && (c.Right <= l || c.Left >= r || c.Bottom <= t || c.Top >= b))
            return false;

        return true;
    }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int pt_x;
        public int pt_y;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle, int X, int Y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int nExitCode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PeekMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG lpMsg);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DispatchMessage(ref MSG lpMsg);
    [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr hInstance, int lpCursorName);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? lpModuleName);
}
