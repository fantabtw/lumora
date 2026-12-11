using System;
using System.Runtime.InteropServices;

namespace Glowbeat
{
    static class Native
    {
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        public const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        public static readonly IntPtr HWND_TOPMOST = new(-1);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        /// Borderless but NOT AllowsTransparency: stays on the GPU. DWM gives rounded corners + shadow.
        public static void ChromeLess(System.Windows.Window w, double resize)
        {
            System.Windows.Shell.WindowChrome.SetWindowChrome(w, new System.Windows.Shell.WindowChrome
            { CaptionHeight = 0, GlassFrameThickness = new System.Windows.Thickness(0), ResizeBorderThickness = new System.Windows.Thickness(resize), UseAeroCaptionButtons = false });
            w.SourceInitialized += (_, __) =>
            {
                var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                int round = 2, dark = 1;
                DwmSetWindowAttribute(h, 33, ref round, 4);
                DwmSetWindowAttribute(h, 20, ref dark, 4);
            };
        }

        public static void MakeOverlay(IntPtr h, bool clickThrough)
        {
            int s = GetWindowLong(h, GWL_EXSTYLE) | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            if (clickThrough) s |= WS_EX_TRANSPARENT;
            SetWindowLong(h, GWL_EXSTYLE, s);
        }

        /// True when the foreground app covers the whole given screen (games, video full screen).
        /// True when the desktop itself (no app window) is in front.
        public static bool DesktopInFront()
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == GetShellWindow() || fg == GetDesktopWindow()) return true;
            var sb = new System.Text.StringBuilder(64); GetClassName(fg, sb, 64);
            var c = sb.ToString(); return c == "WorkerW" || c == "Progman" || c == "Shell_TrayWnd";
        }

        public static bool FullscreenOn(System.Drawing.Rectangle screen)
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == GetShellWindow() || fg == GetDesktopWindow()) return false;
            var sb = new System.Text.StringBuilder(64); GetClassName(fg, sb, 64);
            var cls = sb.ToString(); if (cls == "WorkerW" || cls == "Progman") return false;
            GetWindowRect(fg, out var r);
            return r.L <= screen.Left && r.T <= screen.Top && r.R >= screen.Right && r.B >= screen.Bottom;
        }
    }
}

namespace Glowbeat
{
    static class Desktop
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string c, string n);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr c, IntPtr p);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);

        /// The layer between the wallpaper and the desktop icons (the classic WorkerW trick).
        public static IntPtr WallpaperLayer()
        {
            var progman = FindWindow("Progman", null);
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out _);
            IntPtr worker = IntPtr.Zero;
            EnumWindows((h, l) =>
            {
                if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    worker = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                return true;
            }, IntPtr.Zero);
            if (worker == IntPtr.Zero) worker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null); // Windows 11 24H2+
            return worker != IntPtr.Zero ? worker : progman;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);

        /// The top-level window that holds the desktop icons (Progman, or a WorkerW on some setups).
        public static IntPtr IconsHost()
        {
            IntPtr host = IntPtr.Zero;
            var progman = FindWindow("Progman", null);
            if (FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return progman;
            EnumWindows((h, l) => { if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) { host = h; return false; } return true; }, IntPtr.Zero);
            return host != IntPtr.Zero ? host : progman;
        }


        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        /// Test helper: true when the first visible window underneath `hwnd` is the desktop itself.
        public static bool IsRightAboveDesktop(IntPtr hwnd)
        {
            var host = IconsHost(); var n = GetWindow(hwnd, 2);
            for (int i = 0; i < 60 && n != IntPtr.Zero; i++) { if (n == host) return true; if (IsWindowVisible(n) && !IsIconic(n)) return false; n = GetWindow(n, 2); }   // minimised windows live at the bottom: not a problem
            return false;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
        /// Debug: what is sitting where the desktop should be (first visible window under hwnd, or "bottom of stack").
        public static string DescribeBelow(IntPtr hwnd)
        {
            var n = GetWindow(hwnd, 2);
            for (int i = 0; i < 40 && n != IntPtr.Zero; i++)
            {
                if (IsWindowVisible(n) && !IsIconic(n)) { var c = new System.Text.StringBuilder(80); var t = new System.Text.StringBuilder(80); Native.GetClassName(n, c, 80); GetWindowText(n, t, 80); return $"'{t}' [{c}]"; }
                n = GetWindow(n, 2);
            }
            return "bottom of stack (under the desktop)";
        }

        /// Puts a window directly ABOVE the desktop (so it's visible) but below every app window.
        public static void PlaceJustAboveDesktop(IntPtr hwnd)
        {
            var host = IconsHost(); if (host == IntPtr.Zero) return;
            var above = GetWindow(host, 3);                    // GW_HWNDPREV: the window sitting right on top of the desktop
            if (above == hwnd) return;                         // already there
            Native.SetWindowPos(hwnd, above == IntPtr.Zero ? new IntPtr(1) : above, 0, 0, 0, 0, 0x0010 | 0x0002 | 0x0001);
        }

        static IntPtr Icons()
        {
            IntPtr view = FindWindowEx(FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view == IntPtr.Zero)
                EnumWindows((h, l) => { var v = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null); if (v != IntPtr.Zero) view = v; return true; }, IntPtr.Zero);
            return FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
        }

        static bool _cleared;
        public static bool Cleared => _cleared;
        /// "Clear your desk": hides icons + minimises windows; second call brings them back.
        public static void ToggleClear()
        {
            _cleared = !_cleared;
            ShowWindow(Icons(), _cleared ? 0 : 5);
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                if (_cleared) shell.MinimizeAll(); else shell.UndoMinimizeALL();
            }
            catch { }
        }
    }
}
