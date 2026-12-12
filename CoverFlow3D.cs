using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace Glowbeat
{
    /// Real perspective cover flow: the focused album faces you, the rest stand angled off to the left
    /// (and right when browsing), with mirror reflections on a dark floor. ~10 textured quads = cheap on the GPU.
    public class CoverFlow3D : Grid
    {
        class Item
        {
            public GeometryModel3D Face, Mirror;
            public SolidColorBrush Shade, MirrorShade;
            public RotateTransform3D Rot; public TranslateTransform3D Move;
            public RadialGradientBrush Light; public double Hover;
        }

        readonly Viewport3D _vp = new() { ClipToBounds = false, IsHitTestVisible = true };
        readonly Model3DGroup _scene = new();
        readonly List<Item> _items = new();
        readonly Dictionary<GeometryModel3D, int> _lookup = new();
        readonly Ellipse _halo = new() { IsHitTestVisible = false, Opacity = .55 };
        readonly RadialGradientBrush _haloBrush = new();
        double _pos, _target = 0; int _hover = -1; Rectangle _floor;
        public double Position => _pos;
        public int Count => _items.Count;
        public double Target { get => _target; set => _target = Math.Clamp(value, 0, Math.Max(0, _items.Count - 1)); }
        public event Action<int> Clicked, RightClicked;
        public PerspectiveCamera Camera => (PerspectiveCamera)_vp.Camera;

        // layout knobs (world units) — the app window and desktop mode use different looks
        public double CoverW = 1.5, CoverH = 1.5, CenterX = 0.9, Spread = 1.25, Step = .3, Angle = 62, Depth = 1.1, HaloShiftX = .1;
        public double LightStrength = 120;
        public bool Mirror = true, ShadeSides = true, Halo = true; public double MaxSide = 7.5;
        MeshGeometry3D _faceMesh, _mirrorMesh;

        public CoverFlow3D()
        {
            Background = Brushes.Transparent; ClipToBounds = true;
            _haloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(150, 255, 80, 200), 0));
            _haloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 80, 200), 1));
            _halo.Fill = _haloBrush; Children.Add(_halo);
            _vp.Camera = new PerspectiveCamera(new Point3D(0, 0.05, 8.6), new Vector3D(0, -0.02, -1), new Vector3D(0, 1, 0), 40);
            _scene.Children.Add(new AmbientLight(Colors.White));
            _vp.Children.Add(new ModelVisual3D { Content = _scene });
            Children.Add(_vp);
            // floor fade over the reflections
            _floor = new Rectangle
            {
                IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Bottom, Height = 160,
                Fill = new LinearGradientBrush(Color.FromArgb(0, 8, 8, 12), Color.FromArgb(235, 8, 8, 12), 90)
            };
            Children.Add(_floor);
            MouseWheel += (_, e) => Target -= Math.Sign(e.Delta);
            MouseLeftButtonUp += (_, e) => { var i = HitIndex(e.GetPosition(_vp)); if (i >= 0) Clicked?.Invoke(i); };
            MouseRightButtonUp += (_, e) => { var i = HitIndex(e.GetPosition(_vp)); if (i >= 0) RightClicked?.Invoke(i); };
            SizeChanged += (_, __) => Layout();
            Loaded += (_, __) => { _floor.Visibility = Mirror && _items.Count > 0 ? Visibility.Visible : Visibility.Collapsed; _halo.Visibility = Halo ? Visibility.Visible : Visibility.Collapsed; };
            MouseMove += (_, e) =>
            {
                var (i, uv) = HitUv(e.GetPosition(_vp));
                _hover = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Arrow;
                if (i >= 0) { _items[i].Light.Center = _items[i].Light.GradientOrigin = uv; }
            };
            MouseLeave += (_, __) => _hover = -1;
        }

        int HitIndex(Point p)
        {
            int found = -1;
            VisualTreeHelper.HitTest(_vp, null, r =>
            {
                if (r is RayMeshGeometry3DHitTestResult m && m.ModelHit is GeometryModel3D g && _lookup.TryGetValue(g, out var i)) { found = i; return HitTestResultBehavior.Stop; }
                return HitTestResultBehavior.Continue;
            }, new PointHitTestParameters(p));
            return found;
        }

        (int, Point) HitUv(Point p)
        {
            int found = -1; Point uv = new(.5, .5);
            VisualTreeHelper.HitTest(_vp, null, r =>
            {
                if (r is RayMeshGeometry3DHitTestResult m && m.ModelHit is GeometryModel3D g && _lookup.TryGetValue(g, out var i))
                {
                    found = i; var h = m.PointHit; uv = new Point((h.X + CoverW / 2) / CoverW, 1 - (h.Y + CoverH / 2) / CoverH);
                    return HitTestResultBehavior.Stop;
                }
                return HitTestResultBehavior.Continue;
            }, new PointHitTestParameters(p));
            return (found, uv);
        }

        MeshGeometry3D Quad(bool mirror)
        {
            double h = CoverW / 2, v = CoverH / 2;
            var m = new MeshGeometry3D();
            if (!mirror)
            {
                m.Positions = new Point3DCollection { new(-h, -v, 0), new(h, -v, 0), new(h, v, 0), new(-h, v, 0) };
                m.TextureCoordinates = new PointCollection { new(0, 1), new(1, 1), new(1, 0), new(0, 0) };
            }
            else // flipped copy hanging below the cover
            {
                double y0 = -v - 0.02, y1 = y0 - CoverH;
                m.Positions = new Point3DCollection { new(-h, y1, 0), new(h, y1, 0), new(h, y0, 0), new(-h, y0, 0) };
                m.TextureCoordinates = new PointCollection { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };
            }
            m.TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 };
            m.Freeze(); return m;
        }

        public void SetCovers(IList<ImageSource> images, int focus)
        {
            _scene.Children.Clear(); _scene.Children.Add(new AmbientLight(Colors.White));
            _items.Clear(); _lookup.Clear(); _faceMesh = Quad(false); _mirrorMesh = Quad(true); _halo.Visibility = Halo ? Visibility.Visible : Visibility.Collapsed; _floor.Visibility = Mirror ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < images.Count; i++)
            {
                var img = new ImageBrush(images[i]) { Stretch = Stretch.Fill };   // Fill: the texture already has the card's shape RenderOptions.SetCachingHint(img, CachingHint.Cache);
                var it = new Item
                {
                    Shade = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)), MirrorShade = new SolidColorBrush(Color.FromArgb(200, 8, 8, 12)),
                    Rot = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0)), Move = new TranslateTransform3D()
                };
                it.Light = new RadialGradientBrush { RadiusX = .55, RadiusY = .55 };
                it.Light.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0)); it.Light.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
                var faceMat = new MaterialGroup(); faceMat.Children.Add(new DiffuseMaterial(img)); faceMat.Children.Add(new DiffuseMaterial(it.Shade)); faceMat.Children.Add(new DiffuseMaterial(it.Light));
                var mirMat = new MaterialGroup(); mirMat.Children.Add(new DiffuseMaterial(img)); mirMat.Children.Add(new DiffuseMaterial(it.MirrorShade));
                var tg = new Transform3DGroup(); tg.Children.Add(it.Rot); tg.Children.Add(it.Move);
                it.Face = new GeometryModel3D(_faceMesh, faceMat) { BackMaterial = faceMat, Transform = tg };
                it.Mirror = new GeometryModel3D(_mirrorMesh, mirMat) { BackMaterial = mirMat, Transform = tg };
                _items.Add(it); _lookup[it.Face] = i;
            }
            _target = _pos = Math.Clamp(focus, 0, Math.Max(0, images.Count - 1));
            Layout();
        }

        public void SetGlow(Color c)
        {
            _haloBrush.GradientStops[0].Color = Color.FromArgb(150, c.R, c.G, c.B);
            _haloBrush.GradientStops[1].Color = Color.FromArgb(0, c.R, c.G, c.B);
        }

        public string Debug() => $"items={_items.Count} scene={_scene.Children.Count} pos={_pos} target={_target} hover={_hover} size={ActualWidth:0}x{ActualHeight:0} vis={IsVisible} op={Opacity} hov0={(_items.Count > 0 ? _items[^1].Hover : -9)} x={(_items.Count > 0 ? _items[^1].Move.OffsetX : -9)} z={(_items.Count > 0 ? _items[^1].Move.OffsetZ : -9)}";
        /// returns true while animating
        public bool Tick(double dt, double pulse)
        {
            _halo.Opacity = .45 + pulse * .35;
            bool hoverMoving = false;
            for (int i = 0; i < _items.Count; i++)
            {
                double want = i == _hover ? 1 : 0, h = _items[i].Hover;
                if (Math.Abs(h - want) > .005) { _items[i].Hover = h + (want - h) * Math.Min(1, dt * 12); hoverMoving = true; }
                else _items[i].Hover = want;
            }
            if (hoverMoving && Math.Abs(_pos - _target) < .001) { Layout(); return true; }
            if (Math.Abs(_pos - _target) < .001) return false;
            _pos += (_target - _pos) * Math.Min(1, dt * 8);
            if (Math.Abs(_pos - _target) < .001) _pos = _target;
            Layout(); return true;
        }

        void Layout()
        {
            // halo behind the focused cover (2D, cheap)
            double hs = Math.Min(ActualHeight, ActualWidth) * .8;
            _halo.Width = _halo.Height = hs; _halo.HorizontalAlignment = HorizontalAlignment.Left; _halo.VerticalAlignment = VerticalAlignment.Top;
            _halo.Margin = new Thickness(ActualWidth / 2 + ActualWidth * HaloShiftX - hs / 2, ActualHeight * .45 - hs / 2, 0, 0);

            // painter's order: farthest first so transparency/overlap draws right
            var order = new List<int>(); for (int i = 0; i < _items.Count; i++) order.Add(i);
            order.Sort((x, y) => Math.Abs(y - _pos).CompareTo(Math.Abs(x - _pos)));
            _scene.Children.Clear(); _scene.Children.Add(new AmbientLight(Colors.White));
            foreach (var i in order)
            {
                var it = _items[i];
                double off = i - _pos, a = Math.Abs(off), s = Math.Sign(off), near = Math.Min(a, 1);
                // left stack for earlier items, right for later ones
                double x = CenterX + s * (near * Spread + Math.Max(0, a - 1) * Step);
                double z = -near * Depth - Math.Max(0, a - 1) * .08;
                double ang = -s * near * Angle;
                ((AxisAngleRotation3D)it.Rot.Rotation).Angle = ang;
                double hv = it.Hover;
                it.Move.OffsetX = x; it.Move.OffsetZ = z + hv * .35; it.Move.OffsetY = hv * .06;
                it.Light.GradientStops[0].Color = Color.FromArgb((byte)(LightStrength * hv), 255, 255, 255);
                byte shade = ShadeSides ? (byte)(Math.Min(190, near * 110 + Math.Max(0, a - 1) * 18) * (1 - hv * .75)) : (byte)0;
                it.Shade.Color = Color.FromArgb(shade, 6, 6, 10);
                if (a > MaxSide) continue; // off-screen, skip drawing
                if (Mirror) _scene.Children.Add(it.Mirror); _scene.Children.Add(it.Face);
            }
        }
    }
}
