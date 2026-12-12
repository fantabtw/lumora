using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using WinScreen = System.Windows.Forms.Screen;

namespace Glowbeat
{
    /// Transparent, click-through window that shows the edge light on top of one monitor. The drawing itself is EdgeGlow.
    public class EdgeWindow : Window
    {
        public readonly WinScreen Screen;
        public readonly EdgeGlow Glow = new();

        public EdgeWindow(WinScreen screen)
        {
            Screen = screen;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            Content = Glow;
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.MakeOverlay(h, true);
                var b = Screen.Bounds;
                Native.SetWindowPos(h, Native.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height, 0x0010);
            };
        }
    }
}
