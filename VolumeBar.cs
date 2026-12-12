using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Glowbeat
{
    /// A slim volume bar like Spotify's: speaker button (click = mute), a track you click or drag, and the mouse wheel.
    /// While dragging it reports the level a few times a second and once more on release, so Spotify isn't flooded with requests.
    public class VolumeBar : StackPanel
    {
        public static readonly string[] Colors_ = { "Song colours", "Liquid glass", "White", "Pink", "Blue", "Green", "Gold", "Red", "Custom" };
        readonly TextBlock _icon = new() { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        readonly Border _track = new() { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)) };
        readonly Border _fill = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.White };
        readonly Border _knob = new() { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0, IsHitTestVisible = false };
        readonly Grid _hit = new() { Height = 26, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        readonly DispatcherTimer _send = new() { Interval = TimeSpan.FromMilliseconds(180) };
        int _value = 60, _sent = -1, _beforeMute = 60; bool _drag; DateTime _touched;

        /// Called with 0..100 when the user changes the level.
        public Action<int> Changed;
        public int Value => _value;
        /// True for a moment after the user moved it, so a slightly stale reading from Spotify doesn't make it jump back.
        public bool Busy => _drag || (DateTime.UtcNow - _touched).TotalSeconds < 2.5;

        public VolumeBar(double width = 96)
        {
            Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center; ToolTip = "Volume  ·  click the speaker to mute  ·  scroll to adjust";
            var btn = new Border { Width = 30, Height = 30, Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = _icon };
            _icon.HorizontalAlignment = HorizontalAlignment.Center;
            btn.MouseLeftButtonUp += (_, e) => { if (_value > 0) { _beforeMute = _value; Set(0, true); } else Set(Math.Max(10, _beforeMute), true); e.Handled = true; };
            Children.Add(btn);
            _hit.Width = width; _track.VerticalAlignment = _fill.VerticalAlignment = _knob.VerticalAlignment = VerticalAlignment.Center;
            _hit.Children.Add(_track); _hit.Children.Add(_fill); _hit.Children.Add(_knob); Children.Add(_hit);
            _hit.MouseEnter += (_, __) => _knob.Opacity = 1; _hit.MouseLeave += (_, __) => { if (!_drag) _knob.Opacity = 0; };
            _hit.MouseLeftButtonDown += (_, e) => { _drag = true; _hit.CaptureMouse(); FromMouse(e); _send.Start(); e.Handled = true; };
            _hit.MouseMove += (_, e) => { if (_drag) FromMouse(e); };
            _hit.MouseLeftButtonUp += (_, e) => { if (!_drag) return; _drag = false; _hit.ReleaseMouseCapture(); _send.Stop(); if (!_hit.IsMouseOver) _knob.Opacity = 0; Report(); e.Handled = true; };
            MouseWheel += (_, e) => { Set(_value + (e.Delta > 0 ? 5 : -5), true); e.Handled = true; };
            _send.Tick += (_, __) => Report();
            SizeChanged += (_, __) => Paint(); Loaded += (_, __) => Paint();
        }

        void FromMouse(MouseEventArgs e) { double w = Math.Max(1, _hit.ActualWidth); Set((int)Math.Round(Math.Clamp(e.GetPosition(_hit).X / w, 0, 1) * 100), false); }
        void Report() { if (_value == _sent) return; _sent = _value; _touched = DateTime.UtcNow; Changed?.Invoke(_value); }
        void Set(int v, bool report) { _value = Math.Clamp(v, 0, 100); _touched = DateTime.UtcNow; Paint(); if (report) Report(); }

        /// Shows the level Spotify reports (ignored while the user is moving the bar).
        public void Show(int percent) { if (percent < 0 || Busy) return; _value = Math.Clamp(percent, 0, 100); _sent = _value; Paint(); }

        public void SetColor(Color c) { var b = new SolidColorBrush(c); b.Freeze(); _fill.Background = b; }

        /// Applies the chosen look: a colour, or "Liquid glass" (a clear glass tube with a bright fill, like the panels).
        public void Apply(string name, string custom, Color song)
        {
            bool glass = name == "Liquid glass";
            _track.Height = _fill.Height = glass ? 7 : 4; _track.CornerRadius = _fill.CornerRadius = new CornerRadius(glass ? 3.5 : 2);
            _track.BorderThickness = new Thickness(glass ? .7 : 0); _track.BorderBrush = glass ? new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)) : null;
            _track.Background = new SolidColorBrush(Color.FromArgb(glass ? (byte)36 : (byte)60, 255, 255, 255));
            if (!glass) { SetColor(Pick(name, custom, song)); _knob.Effect = null; return; }
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(245, 255, 255, 255), 0)); g.GradientStops.Add(new GradientStop(Color.FromArgb(150, 255, 255, 255), .55)); g.GradientStops.Add(new GradientStop(Color.FromArgb(205, 255, 255, 255), 1));
            g.Freeze(); _fill.Background = g;
            _knob.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Opacity = .6, Color = Colors.White };
        }

        void Paint()
        {
            double w = _hit.ActualWidth > 0 ? _hit.ActualWidth : _hit.Width;
            _fill.Width = w * _value / 100.0; _knob.Margin = new Thickness(Math.Clamp(w * _value / 100.0 - 6, 0, Math.Max(0, w - 12)), 0, 0, 0);
            _icon.Text = _value == 0 ? "" : _value < 34 ? "" : _value < 67 ? "" : "";
        }

        public static Color Pick(string name, string custom, Color song) => name switch
        {
            "White" => Colors.White, "Pink" => Color.FromRgb(255, 110, 215), "Blue" => Color.FromRgb(90, 185, 255), "Green" => Color.FromRgb(30, 215, 96),
            "Gold" => Color.FromRgb(255, 205, 90), "Red" => Color.FromRgb(255, 90, 90), "Custom" => Hex(custom), _ => song
        };
        static Color Hex(string s) { try { return (Color)ColorConverter.ConvertFromString(s); } catch { return Colors.White; } }
    }
}
