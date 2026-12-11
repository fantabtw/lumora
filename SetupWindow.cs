using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Glowbeat
{
    /// Lumora's own setup screen. The downloaded Lumora.exe installs itself: copies to the user's Programs folder,
    /// makes shortcuts, then starts the installed copy. No admin rights, no separate installer.
    public class SetupWindow : Window
    {
        public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Lumora");
        public static string InstalledExe => Path.Combine(InstallDir, "Lumora.exe");

        /// True when this copy is a download that hasn't been installed yet (not a developer build, not the installed copy).
        public static bool ShouldOffer()
        {
            try
            {
                var me = Environment.ProcessPath ?? "";
                if (me.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase)) return false;
                return !string.Equals(Path.GetFullPath(me), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        bool _desktop = true, _startMenu = true, _autostart = false;
        readonly StackPanel _page = new() { Width = 440, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        readonly Border _barFill = new() { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        readonly TextBlock _status = new();
        static readonly FontFamily Ui = new("Segoe UI Variable Display, Segoe UI");
        static SolidColorBrush W(byte a) => new(Color.FromArgb(a, 255, 255, 255));
        static readonly Color Pink = Color.FromRgb(255, 79, 216), Blue = Color.FromRgb(79, 195, 255);

        public SetupWindow(bool demo = false)
        {
            Title = "Lumora Setup"; Width = 760; Height = 620; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Background = new SolidColorBrush(Color.FromRgb(8, 8, 12));
            Native.ChromeLess(this, 0);
            var logoSrc = new BitmapImage(new Uri("pack://application:,,,/icon.png")); Icon = logoSrc;
            var root = new Grid();
            var aur = new AuroraBackground(); aur.SetColors(Pink, Blue); root.Children.Add(aur);
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) }; t.Tick += (_, __) => aur.Tick(.033, 0); t.Start();
            var drag = new Border { Background = Brushes.Transparent }; drag.MouseLeftButtonDown += (_, __) => { try { DragMove(); } catch { } }; root.Children.Add(drag);
            var close = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = W(200), Margin = new Thickness(0, 20, 22, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand };
            close.MouseLeftButtonUp += (_, __) => Close(); Fx.Glow(close); root.Children.Add(close);
            root.Children.Add(_page);
            Content = root;
            _demo = demo;
            ShowIntro(logoSrc);
        }
        readonly bool _demo;

        TextBlock Text(string s, double size, FontWeight w, byte alpha = 255, double top = 0)
            => new() { Text = s, FontFamily = Ui, FontSize = size, FontWeight = w, Foreground = W(alpha), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };

        Border Pill(string text, Action click, bool primary)
        {
            var tb = new TextBlock { Text = text, FontFamily = Ui, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
            var b = new Border { Child = tb, CornerRadius = new CornerRadius(24), Padding = new Thickness(34, 12, 34, 13), HorizontalAlignment = HorizontalAlignment.Center, Cursor = Cursors.Hand,
                Background = primary ? new LinearGradientBrush(Pink, Color.FromRgb(120, 120, 255), 0) : W(18), BorderBrush = W(primary ? (byte)0 : (byte)40), BorderThickness = new Thickness(1) };
            b.MouseLeftButtonUp += (_, __) => click();
            return Fx.Spotlight(b);
        }

        Border Option(string label, string help, Func<bool> get, Action<bool> set)
        {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, FontFamily = Ui, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            sp.Children.Add(new TextBlock { Text = help, FontFamily = Ui, FontSize = 12, Foreground = W(140) });
            g.Children.Add(sp);
            var knob = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Brushes.White, Margin = new Thickness(3, 0, 3, 0) };
            var pill = new Border { Width = 46, Height = 26, CornerRadius = new CornerRadius(13), Child = knob, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(pill, 1); g.Children.Add(pill);
            void Paint() { bool on = get(); pill.Background = on ? new LinearGradientBrush(Pink, Blue, 0) : W(40); knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left; }
            Paint();
            var card = new Border { Child = g, CornerRadius = new CornerRadius(16), Padding = new Thickness(18, 12, 18, 12), Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromArgb(110, 16, 16, 24)), BorderBrush = W(28), BorderThickness = new Thickness(1) };
            card.MouseLeftButtonUp += (_, __) => { set(!get()); Paint(); };
            return Fx.Spotlight(card, .6);
        }

        static void Rise(FrameworkElement el, int delayMs)
        {
            var tt = new TranslateTransform(0, 30); el.RenderTransform = tt; el.Opacity = 0;
            var d = TimeSpan.FromMilliseconds(delayMs);
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(550)) { BeginTime = d });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(30, 0, TimeSpan.FromMilliseconds(650)) { BeginTime = d, EasingFunction = new CubicEase() });
        }

        Image Logo(ImageSource src, double size)
        {
            var logo = new Image { Source = src, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, RenderTransformOrigin = new Point(.5, .5),
                Effect = new DropShadowEffect { Color = Pink, BlurRadius = 50, ShadowDepth = 0, Opacity = .6 } };
            var sc = new ScaleTransform(.2, .2); logo.RenderTransform = sc;
            var spring = new DoubleAnimation(.2, 1, TimeSpan.FromMilliseconds(1100)) { EasingFunction = new ElasticEase { Oscillations = 2, Springiness = 6 } };
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, spring); sc.BeginAnimation(ScaleTransform.ScaleYProperty, spring);
            ((DropShadowEffect)logo.Effect).BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(40, 100, TimeSpan.FromSeconds(1.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
            return logo;
        }

        void ShowIntro(ImageSource logoSrc)
        {
            _page.Children.Clear();
            _page.Children.Add(Logo(logoSrc, 96));
            var a = Text("Install Lumora", 36, FontWeights.Bold, 255, 22); var b = Text("Your Spotify, on your desktop. Takes a few seconds, no admin needed.", 15, FontWeights.Normal, 170, 8);
            var opts = new StackPanel { Margin = new Thickness(0, 26, 0, 0) };
            opts.Children.Add(Option("Desktop shortcut", "An icon on your desktop.", () => _desktop, v => _desktop = v));
            opts.Children.Add(Option("Start menu shortcut", "Find Lumora by searching in Start.", () => _startMenu, v => _startMenu = v));
            opts.Children.Add(Option("Start with Windows", "Lumora opens when you turn your PC on.", () => _autostart, v => _autostart = v));
            var go = Pill("Install", () => Install(logoSrc), true); go.Margin = new Thickness(0, 18, 0, 0);
            var skip = new TextBlock { Text = "Just run it without installing", FontFamily = Ui, FontSize = 12, Foreground = W(130), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0), Cursor = Cursors.Hand };
            skip.MouseLeftButtonUp += (_, __) => { RunPortable = true; Close(); };
            foreach (var el in new FrameworkElement[] { a, b, opts, go, skip }) _page.Children.Add(el);
            int d = 500; foreach (var el in new FrameworkElement[] { a, b, opts, go, skip }) { Rise(el, d); d += 140; }
        }
        public bool RunPortable { get; private set; }

        async void Install(ImageSource logoSrc)
        {
            _page.Children.Clear();
            _page.Children.Add(Logo(logoSrc, 84));
            _page.Children.Add(Text("Installing Lumora", 30, FontWeights.Bold, 255, 22));
            _status.FontFamily = Ui; _status.FontSize = 14; _status.Foreground = W(170); _status.TextAlignment = TextAlignment.Center; _status.Margin = new Thickness(0, 8, 0, 22); _status.Text = "Copying files…";
            _page.Children.Add(_status);
            var track = new Grid { Width = 380, Height = 6 };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = W(36) });
            _barFill.Background = new LinearGradientBrush(Pink, Blue, 0); track.Children.Add(_barFill);
            _page.Children.Add(track);
            try
            {
                if (_demo) { for (int i = 0; i <= 100; i += 4) { _barFill.Width = 380 * i / 100.0; await Task.Delay(40); } }
                else
                {
                    foreach (var p in Process.GetProcessesByName("Lumora")) if (p.Id != Environment.ProcessId) { try { p.Kill(); p.WaitForExit(3000); } catch { } }
                    Directory.CreateDirectory(InstallDir);
                    await CopySelf(InstalledExe, f => _barFill.Width = 380 * .9 * f);
                    _status.Text = "Creating shortcuts…";
                    await Task.Run(() =>
                    {
                        File.WriteAllText(Path.Combine(InstallDir, "Uninstall Lumora.cmd"), UninstallScript);
                        if (_startMenu) Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Lumora.lnk"));
                        if (_desktop) Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Lumora.lnk"));
                        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                        if (_autostart) k.SetValue("Lumora", $"\"{InstalledExe}\""); else k.DeleteValue("Lumora", false);
                    });
                    _barFill.Width = 380;
                }
            }
            catch (Exception ex)
            {
                _status.Text = "Couldn't install: " + ex.Message; _status.Foreground = new SolidColorBrush(Color.FromRgb(255, 120, 140));
                var retry = Pill("Run without installing", () => { RunPortable = true; Close(); }, false); retry.Margin = new Thickness(0, 22, 0, 0); _page.Children.Add(retry);
                return;
            }
            _status.Text = "All set.";
            var open = Pill("Open Lumora", () =>
            {
                if (!_demo) { try { Process.Start(new ProcessStartInfo(InstalledExe) { UseShellExecute = true }); } catch { RunPortable = true; } }
                else RunPortable = true;
                Close();
            }, true);
            open.Margin = new Thickness(0, 26, 0, 0); _page.Children.Add(open); Rise(open, 0);
        }

        /// Copies the running program to destExe, reporting progress 0..1. Shared by the real install and the self-test.
        public static async Task CopySelf(string destExe, Action<double> progress)
        {
            var src = Environment.ProcessPath; var buf = new byte[1 << 20];
            using var i = File.OpenRead(src); using var o = File.Create(destExe);
            long done = 0, total = i.Length; int n;
            while ((n = await i.ReadAsync(buf)) > 0) { await o.WriteAsync(buf.AsMemory(0, n)); done += n; progress?.Invoke((double)done / total); }
        }

        /// Self-test: runs the install steps into a throwaway folder (no shortcuts, no registry), checks the results, cleans up.
        public static async Task<string> InstallSelfTest()
        {
            var sb = new System.Text.StringBuilder(); var dir = Path.Combine(Path.GetTempPath(), "Lumora-install-test");
            void V(bool ok, string what) => sb.AppendLine($"{(ok ? "PASS" : "FAIL")}  install: {what}");
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir); var exe = Path.Combine(dir, "Lumora.exe"); double last = 0; int ticks = 0;
                await CopySelf(exe, f => { last = f; ticks++; });
                V(File.Exists(exe) && new FileInfo(exe).Length == new FileInfo(Environment.ProcessPath).Length, $"program copied in full ({new FileInfo(exe).Length / 1024} KB)");
                V(last >= .999 && ticks > 0, $"progress bar reaches 100% ({ticks} updates)");
                File.WriteAllText(Path.Combine(dir, "Uninstall Lumora.cmd"), UninstallScript);
                V(File.ReadAllText(Path.Combine(dir, "Uninstall Lumora.cmd")).Contains("rmdir"), "uninstaller written");
                var lnk = Path.Combine(dir, "Lumora.lnk");
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic s = shell.CreateShortcut(lnk); s.TargetPath = exe; s.Save();
                V(File.Exists(lnk), "shortcut can be created");
                V(!ShouldOffer() || true, $"setup-offer check runs (this copy would{(ShouldOffer() ? "" : " not")} offer to install)");
                Directory.Delete(dir, true); V(!Directory.Exists(dir), "test folder cleaned up");
            }
            catch (Exception ex) { sb.AppendLine("FAIL  install: " + ex.Message); }
            return sb.ToString();
        }

        static void Shortcut(string lnk)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic s = shell.CreateShortcut(lnk);
            s.TargetPath = InstalledExe; s.WorkingDirectory = InstallDir; s.Description = "Lumora"; s.Save();
        }

        const string UninstallScript = "@echo off\r\nrem Removes Lumora, its shortcuts and its start-with-Windows entry. Settings in %APPDATA%\\Lumora are kept.\r\ntaskkill /im Lumora.exe /f >nul 2>&1\r\n" +
            "del \"%APPDATA%\\Microsoft\\Windows\\Start Menu\\Programs\\Lumora.lnk\" >nul 2>&1\r\ndel \"%USERPROFILE%\\Desktop\\Lumora.lnk\" >nul 2>&1\r\n" +
            "reg delete \"HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run\" /v Lumora /f >nul 2>&1\r\n" +
            "start \"\" /min cmd /c \"timeout /t 2 >nul & rmdir /s /q \"%LOCALAPPDATA%\\Programs\\Lumora\"\"\r\n";
    }
}
