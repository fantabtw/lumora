using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Glowbeat
{
    /// One place that decides how every panel looks (style + tint), so people can restyle the whole app live.
    public static class Look
    {
        public static readonly string[] Styles = { "Liquid glass", "Frosted", "Solid", "Clear" };
        public static readonly string[] Tints = { "None", "Album", "Pink", "Blue", "Green", "Gold", "Red", "Custom" };
        public static string Style = "Liquid glass", Tint = "None", CustomTint = "#FFFFFF";
        public static Color Album = Color.FromRgb(255, 79, 216);
        static readonly List<WeakReference<Border>> Panels = new();

        static Color TintColor()
        {
            switch (Tint)
            {
                case "Album": return Album;
                case "Pink": return Color.FromRgb(255, 110, 200); case "Blue": return Color.FromRgb(90, 170, 255); case "Green": return Color.FromRgb(90, 230, 150);
                case "Gold": return Color.FromRgb(255, 200, 90); case "Red": return Color.FromRgb(255, 90, 90);
                case "Custom": try { return (Color)ColorConverter.ConvertFromString(CustomTint); } catch { return Colors.White; }
                default: return Colors.White;
            }
        }
        static Color Mix(Color c, byte a, double strength)
        {   // white glass pulled toward the tint colour
            if (Tint == "None") return Color.FromArgb(a, 255, 255, 255);
            return Color.FromArgb(a, (byte)(255 + (c.R - 255) * strength), (byte)(255 + (c.G - 255) * strength), (byte)(255 + (c.B - 255) * strength));
        }

        public static Brush Fill()
        {
            var t = TintColor(); var dir0 = new Point(0, 0); var dir1 = new Point(1, 1);
            switch (Style)
            {
                case "Frosted": return new SolidColorBrush(Tint == "None" ? Color.FromArgb(150, 22, 24, 32) : Color.FromArgb(150, (byte)(t.R * .22 + 14), (byte)(t.G * .22 + 14), (byte)(t.B * .22 + 18)));
                case "Solid": return new SolidColorBrush(Tint == "None" ? Color.FromRgb(20, 21, 28) : Color.FromRgb((byte)(t.R * .16 + 14), (byte)(t.G * .16 + 14), (byte)(t.B * .16 + 18)));
                case "Clear": return new SolidColorBrush(Mix(t, 10, .9));
                default:
                    {   // liquid glass, built from layers: a clear body, a band of light across the top (like a curved surface catching it),
                        // a soft glow rising from the bottom edge, and a bright corner highlight
                        var g = new DrawingGroup(); var r = new RectangleGeometry(new Rect(0, 0, 1, 1));
                        g.Children.Add(new GeometryDrawing(new LinearGradientBrush(new GradientStopCollection {
                            new(Mix(t, 46, .55), 0), new(Mix(t, 16, .7), .35), new(Tint == "None" ? Color.FromArgb(26, 14, 16, 24) : Color.FromArgb(34, (byte)(t.R * .3), (byte)(t.G * .3), (byte)(t.B * .3)), .7), new(Mix(t, 30, .6), 1) }, dir0, dir1), null, r));
                        g.Children.Add(new GeometryDrawing(new LinearGradientBrush(new GradientStopCollection {
                            new(Mix(t, 64, .3), 0), new(Mix(t, 22, .4), .16), new(Mix(t, 0, .4), .46) }, new Point(0, 0), new Point(0, 1)), null, r));
                        g.Children.Add(new GeometryDrawing(new LinearGradientBrush(new GradientStopCollection {
                            new(Mix(t, 0, .5), .72), new(Mix(t, 26, .5), 1) }, new Point(0, 0), new Point(0, 1)), null, r));
                        g.Children.Add(new GeometryDrawing(new RadialGradientBrush(Mix(t, 70, .3), Mix(t, 0, .3)) { Center = new Point(.06, 0), GradientOrigin = new Point(.06, 0), RadiusX = .38, RadiusY = .9 }, null, r));
                        return new DrawingBrush(g) { Stretch = Stretch.Fill };
                    }
            }
        }

        public static Brush Rim()
        {
            var t = TintColor();
            if (Style == "Solid") return new SolidColorBrush(Mix(t, 34, .6));
            if (Style == "Frosted") return new SolidColorBrush(Mix(t, 46, .6));
            return new LinearGradientBrush(new GradientStopCollection {
                new(Mix(t, 245, .25), 0), new(Mix(t, 90, .5), .18), new(Mix(t, 30, .6), .5), new(Mix(t, 60, .5), .82), new(Mix(t, 190, .35), 1) }, new Point(0, 0), new Point(1, 1));
        }

        /// Styles a panel now and keeps it in sync when the look changes later.
        public static T Panel<T>(T b) where T : Border
        {
            b.Background = Fill(); b.BorderBrush = Rim(); b.BorderThickness = new Thickness(Style == "Liquid glass" ? 1.6 : 1.1);
            Panels.Add(new WeakReference<Border>(b));
            return b;
        }

        public static void Load(Settings cfg) { Style = cfg.PanelStyle; Tint = cfg.PanelTint; CustomTint = cfg.PanelCustomTint; }

        public static void Apply()
        {
            Panels.RemoveAll(w => !w.TryGetTarget(out _));
            foreach (var w in Panels) if (w.TryGetTarget(out var b)) { b.Background = Fill(); b.BorderBrush = Rim(); b.BorderThickness = new Thickness(Style == "Liquid glass" ? 1.6 : 1.1); }
        }
    }
}
