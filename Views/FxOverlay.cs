using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KUID.Services;
using KUID.Services.Fx;

namespace KUID.Views
{
    /// <summary>Lo que el panel necesita de cualquier capa de efectos (motor de partículas clásico o motor de recetas).</summary>
    internal interface IFxLayer
    {
        void Stop();
        void SetEnergySaver(bool on);
        void Poke();
        void Suspend(bool on);
    }

    /// <summary>
    /// Capa transparente que dibuja una <see cref="FxSimulation"/> (motor de recetas) encima — o detrás — de los iconos del panel.
    /// Comparte con <see cref="ParticleOverlay"/> el regulador de coste <c>FxThrottle</c> (pantalla tapada, batería, usuario ausente),
    /// el modo ahorro y la pausa por panel invisible. Reacciona al ratón: atrae, repele y lanza ráfagas al hacer clic.
    /// No captura el ratón: el panel le avisa del puntero.
    /// </summary>
    internal sealed class FxOverlay : FrameworkElement, IFxLayer
    {
        private const int Levels = 12;
        private const double IdleGraceSeconds = 10.0, FadeSeconds = 1.5, RecentUseSeconds = 2.0;
        private static readonly Typeface GlyphFace = new Typeface("Consolas");

        private readonly FxRecipe _recipe;
        private readonly FxSimulation _sim;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _last;
        private TimeSpan _lastRenderingTime = TimeSpan.MinValue;
        private bool _running, _stopped, _hooked, _sizeLogged;

        private bool _energySaver, _asleep, _suspended;
        private double _lastPoke, _awake = 1.0;

        private double _brightness = 1.0, _sizeScale = 1.0;
        private string _override = string.Empty;
        private bool _hasBrushes;
        private double _dpi = 1.0;

        // ── Pinceles reutilizables (congelados): nada se crea por fotograma salvo transformaciones de formas ──
        private sealed class PaletteBrushes
        {
            public Brush[] Dots = new Brush[Levels];
            public Pen[] Lines = new Pen[Levels];
            public Brush Glow = Brushes.Transparent;
        }

        private sealed class LayerBrushes
        {
            public PaletteBrushes[] Pal = Array.Empty<PaletteBrushes>();
            public Pen[] Link = new Pen[Levels];
            public Geometry? Poly;
            public readonly Dictionary<int, FormattedText> Glyphs = new();
        }

        private sealed class SurfaceBrushes
        {
            public Brush Sweep = Brushes.Transparent;
            public Brush Glow = Brushes.Transparent;
            public Pen[] Lines = new Pen[Levels];
            public Pen[] Thick = new Pen[Levels];
        }

        private LayerBrushes[] _lb = Array.Empty<LayerBrushes>();
        private SurfaceBrushes[] _sb = Array.Empty<SurfaceBrushes>();

        public FxOverlay(FxRecipe recipe)
        {
            _recipe = recipe;
            _sim = new FxSimulation(recipe);
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
            UseLayoutRounding = false;
            ClipToBounds = true;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += OnVisibleChanged;
        }

        public bool BehindIcons => _recipe.BehindIcons;
        public string RecipeId => _recipe.Id;

        /// <summary>
        /// Velocidad, densidad, brillo (0.2–2), tamaño (0.5–2.5) y viento (-1…1). <paramref name="overrideColors"/> = lista de colores
        /// «#RRGGBB,#RRGGBB» que sustituye a la paleta de la receta; vacío = los colores propios del efecto.
        /// Se puede llamar en caliente (los deslizadores de Configuración).
        /// </summary>
        public void Configure(string overrideColors, double speed, double density, double brightness = 1.0, double size = 1.0, double wind = 0.0)
        {
            _sim.Speed = speed;
            _sim.Density = density;
            _sim.Wind = wind;
            _brightness = AnimationThemes.ClampBrightness(brightness);
            _sizeScale = AnimationThemes.ClampSize(size);

            string ov = AnimationThemes.NormalizeColorList(overrideColors);
            if (!_hasBrushes || ov != _override)
            {
                _override = ov;
                BuildBrushes();
            }
            InvalidateVisual();
        }

        // ── Puntero (lo reenvía el panel) ────────────────────────────────────

        public void OnPointerMove(MouseEventArgs e)
        {
            Poke();
            Point p = e.GetPosition(this);
            bool inside = p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight;
            _sim.SetPointer(p.X, p.Y, inside, e.LeftButton == MouseButtonState.Pressed);
        }

        public void OnPointerButton(MouseButtonEventArgs e)
        {
            Poke();
            Point p = e.GetPosition(this);
            bool inside = p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight;
            _sim.SetPointer(p.X, p.Y, inside, e.ButtonState == MouseButtonState.Pressed);
        }

        public void OnPointerLeave() => _sim.PointerLeft();

        /// <summary>Ráfaga en el centro del panel (para eventos de la app: abrir un acceso, soltar un icono…).</summary>
        public void BurstCenter(double multiplier = 1.0)
        {
            if (ActualWidth > 1) _sim.BurstAt(ActualWidth * 0.5, ActualHeight * 0.5, multiplier);
        }

        // ── Ciclo de vida (mismo patrón que ParticleOverlay) ─────────────────

        public void SetEnergySaver(bool on)
        {
            if (_energySaver == on) return;
            _energySaver = on;
            _lastPoke = _clock.Elapsed.TotalSeconds;
            if (!on) { _awake = 1.0; Wake(); }
        }

        public void Poke()
        {
            _lastPoke = _clock.Elapsed.TotalSeconds;
            if (_asleep) Wake();
        }

        public void Suspend(bool on)
        {
            if (_suspended == on) return;
            _suspended = on;
            if (_running && !_stopped) Reevaluate();
        }

        private void Wake()
        {
            if (_asleep) { _asleep = false; ParticleOverlay.SleepingCount--; }
            if (_running && !_stopped) Reevaluate();
        }

        public void Stop()
        {
            if (_stopped) return;
            _stopped = true;
            StopLoop();
            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
            IsVisibleChanged -= OnVisibleChanged;
        }

        private void OnLoaded(object sender, RoutedEventArgs e) { if (!_stopped && IsVisible) StartLoop(); }
        private void OnUnloaded(object sender, RoutedEventArgs e) => StopLoop();

        private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_stopped) return;
            if ((bool)e.NewValue) StartLoop(); else StopLoop();
        }

        private void StartLoop()
        {
            if (_running || _stopped) return;
            _running = true;
            ParticleOverlay.RunningCount++;
            FxThrottle.Acquire();
            FxThrottle.Changed += Reevaluate;
            Reevaluate();
        }

        private void StopLoop()
        {
            if (!_running) return;
            _running = false;
            ParticleOverlay.RunningCount--;
            if (_asleep) { _asleep = false; ParticleOverlay.SleepingCount--; }
            FxThrottle.Changed -= Reevaluate;
            Hook(false);
            FxThrottle.Release();
        }

        private void Reevaluate()
        {
            bool run = _running && !_stopped && !_asleep && !_suspended && !FxThrottle.Paused && !FxThrottle.IsCovered(this);
            Hook(run);
            if (run) InvalidateVisual();
        }

        private void Hook(bool on)
        {
            if (on == _hooked) return;
            _hooked = on;
            if (on)
            {
                _last = _clock.Elapsed.TotalSeconds;
                CompositionTarget.Rendering += OnFrame;
            }
            else CompositionTarget.Rendering -= OnFrame;
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            if (e is RenderingEventArgs re)
            {
                if (re.RenderingTime == _lastRenderingTime) return;
                _lastRenderingTime = re.RenderingTime;
            }

            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _last;
            double own = _recipe.Fps >= 60 ? 0.0145 : 0.028;
            double minFrame = Math.Max(Math.Max(own, FxThrottle.MinFrameSeconds), FxThrottle.UserMinFrameSeconds);
            if (_energySaver && now - _lastPoke > RecentUseSeconds) minFrame = Math.Max(minFrame, 0.028);
            if (dt < minFrame) return;
            _last = now;

            if (_energySaver)
            {
                bool idle = now - _lastPoke > IdleGraceSeconds;
                double step = dt / FadeSeconds;
                _awake = idle ? Math.Max(0.0, _awake - step) : Math.Min(1.0, _awake + step);
                if (idle && _awake <= 0.0)
                {
                    _asleep = true;
                    ParticleOverlay.SleepingCount++;
                    Hook(false);
                    InvalidateVisual();
                    return;
                }
            }
            else if (_awake < 1.0) _awake = 1.0;

            _sim.Step(dt);
            InvalidateVisual();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            _sim.Resize(sizeInfo.NewSize.Width, sizeInfo.NewSize.Height);
            if (!_sizeLogged && sizeInfo.NewSize.Width > 0)
            {
                _sizeLogged = true;
                Logger.Info($"Efecto «{_recipe.Id}»: capa {sizeInfo.NewSize.Width:0}×{sizeInfo.NewSize.Height:0}, {_sim.Count} partículas, visible={IsVisible}.");
            }
        }

        // ── Pinceles ─────────────────────────────────────────────────────────

        private static Color ParseColor(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Colors.White; }
        }

        private static SolidColorBrush Solid(Color c, double a)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * Math.Clamp(a, 0, 1)), c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        private static Pen MakePen(Color c, double a, double width)
        {
            var p = new Pen(Solid(c, a), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            p.Freeze();
            return p;
        }

        private static Brush MakeGlow(Color c)
        {
            var g = new RadialGradientBrush { GradientOrigin = new Point(0.5, 0.5), Center = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 0.0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(110, c.R, c.G, c.B), 0.35));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1.0));
            g.Freeze();
            return g;
        }

        private static Geometry MakePoly(int sides)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                var pts = new List<Point>();
                for (int i = 0; i < sides; i++)
                {
                    double a = -Math.PI / 2 + i * 2 * Math.PI / sides;
                    pts.Add(new Point(Math.Cos(a), Math.Sin(a)));
                }
                ctx.BeginFigure(pts[0], true, true);
                ctx.PolyLineTo(pts.GetRange(1, pts.Count - 1), true, false);
            }
            geo.Freeze();
            return geo;
        }

        private void BuildBrushes()
        {
            var overrideList = new List<Color>();
            if (_override.Length > 0)
                foreach (string part in _override.Split(','))
                    overrideList.Add(ParseColor(part));

            var layers = _sim.Layers;
            _lb = new LayerBrushes[layers.Count];
            for (int li = 0; li < layers.Count; li++)
            {
                var d = layers[li].Def;
                var lb = new LayerBrushes();

                var colors = new List<Color>();
                if (overrideList.Count > 0) colors.AddRange(overrideList);
                else foreach (string hex in layers[li].Palette) colors.Add(ParseColor(hex));
                if (colors.Count == 0) colors.Add(Colors.White);

                lb.Pal = new PaletteBrushes[colors.Count];
                for (int ci = 0; ci < colors.Count; ci++)
                {
                    var pb = new PaletteBrushes { Glow = MakeGlow(colors[ci]) };
                    for (int l = 0; l < Levels; l++)
                    {
                        double a = (l + 1) / (double)Levels;
                        pb.Dots[l] = Solid(colors[ci], a);
                        pb.Lines[l] = MakePen(colors[ci], a, d.LineWidth);
                    }
                    lb.Pal[ci] = pb;
                }
                for (int l = 0; l < Levels; l++)
                    lb.Link[l] = MakePen(colors[0], (l + 1) / (double)Levels, 1.0);
                if (d.Shape == FxShape.Poly) lb.Poly = MakePoly(d.Sides);
                _lb[li] = lb;
            }

            var surfaces = _recipe.Surfaces;
            _sb = new SurfaceBrushes[surfaces.Count];
            for (int si = 0; si < surfaces.Count; si++)
            {
                var s = surfaces[si];
                Color c = overrideList.Count > 0 ? overrideList[si % overrideList.Count]
                        : s.Color.Length > 0 ? ParseColor(s.Color)
                        : _recipe.Colors.Count > 0 ? ParseColor(_recipe.Colors[0]) : Colors.White;
                var sb = new SurfaceBrushes { Glow = MakeGlow(c) };

                var sweep = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
                sweep.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0.0));
                sweep.GradientStops.Add(new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 0.5));
                sweep.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1.0));
                sweep.Freeze();
                sb.Sweep = sweep;

                for (int l = 0; l < Levels; l++)
                {
                    double a = (l + 1) / (double)Levels;
                    sb.Lines[l] = MakePen(c, a, s.Width);
                    sb.Thick[l] = MakePen(c, a, s.Width * 3);
                }
                _sb[si] = sb;
            }
            _hasBrushes = true;
        }

        // ── Dibujo ───────────────────────────────────────────────────────────

        protected override void OnRender(DrawingContext dc)
        {
            if (!_hasBrushes || _awake <= 0.001) return;
            if (_awake >= 0.999) { RenderCore(dc); return; }
            dc.PushOpacity(_awake);
            RenderCore(dc);
            dc.Pop();
        }

        private static int Lv(double a) => Math.Clamp((int)(a * Levels), 0, Levels - 1);

        private void RenderCore(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 2 || h < 2) return;
            _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            for (int si = 0; si < _recipe.Surfaces.Count && si < _sb.Length; si++)
                RenderSurface(dc, _recipe.Surfaces[si], _sb[si], si, w, h);

            var layers = _sim.Layers;
            for (int li = 0; li < layers.Count && li < _lb.Length; li++)
                RenderLayer(dc, layers[li], _lb[li]);
        }

        private void RenderLayer(DrawingContext dc, FxLayerState ls, LayerBrushes lb)
        {
            FxLayer d = ls.Def;
            ReadOnlySpan<FxParticle> items = ls.Particles;
            if (items.Length == 0) return;

            double b = _brightness;
            double sz = _sizeScale * (b > 1 ? 1 + 0.3 * (b - 1) : 1);

            if (d.LinkDistance > 0 && items.Length > 1) DrawLinks(dc, d, lb, items, b);

            for (int i = 0; i < items.Length; i++)
            {
                ref readonly FxParticle p = ref items[i];
                double a = Math.Clamp(FxSimulation.AlphaAt(d, p) * b, 0, 1);
                if (a < 0.03) continue;

                int lv = Lv(a);
                PaletteBrushes pb = lb.Pal[Math.Min(p.Color, lb.Pal.Length - 1)];
                double r = p.Size * FxSimulation.SizeAt(d, p) * sz;
                var pt = new Point(p.X, p.Y);

                double[]? trail = p.Trail;
                int trailN = p.TrailN;
                if (d.Trail > 0 && trailN > 0 && trail != null && d.Shape != FxShape.Glyph)
                {
                    Point prev = pt;
                    for (int k = 0; k < trailN; k++)
                    {
                        var cur = new Point(trail[k * 2], trail[k * 2 + 1]);
                        double la = a * (1.0 - (k + 1.0) / (trailN + 1.0)) * 0.8;
                        if (la >= 0.03) dc.DrawLine(pb.Lines[Lv(la)], prev, cur);
                        prev = cur;
                    }
                }

                switch (d.Shape)
                {
                    case FxShape.Dot:
                        if (d.Halo)
                        {
                            dc.PushOpacity(a * 0.35);
                            dc.DrawEllipse(pb.Glow, null, pt, r * 3.4, r * 3.4);
                            dc.Pop();
                        }
                        dc.DrawEllipse(pb.Dots[lv], null, pt, r, r);
                        break;

                    case FxShape.Glow:
                        dc.PushOpacity(a);
                        dc.DrawEllipse(pb.Glow, null, pt, r, r);
                        dc.Pop();
                        break;

                    case FxShape.Streak:
                    {
                        double sp = Math.Sqrt(p.VX * p.VX + p.VY * p.VY) + 0.001;
                        double len = r * 2.4;
                        dc.DrawLine(pb.Lines[lv], pt, new Point(p.X - p.VX / sp * len, p.Y - p.VY / sp * len));
                        break;
                    }

                    case FxShape.Ring:
                        dc.DrawEllipse(null, pb.Lines[lv], pt, r, r);
                        break;

                    case FxShape.Spark:
                    {
                        double ang = p.Rot * Math.PI / 180.0;
                        double ca = Math.Cos(ang) * r * 1.7, sa = Math.Sin(ang) * r * 1.7;
                        dc.DrawLine(pb.Lines[lv], new Point(p.X - ca, p.Y - sa), new Point(p.X + ca, p.Y + sa));
                        dc.DrawLine(pb.Lines[lv], new Point(p.X + sa, p.Y - ca), new Point(p.X - sa, p.Y + ca));
                        dc.DrawEllipse(pb.Dots[lv], null, pt, r * 0.45, r * 0.45);
                        break;
                    }

                    case FxShape.Poly:
                    {
                        if (lb.Poly == null) break;
                        double ang = p.Rot * Math.PI / 180.0;
                        double c = Math.Cos(ang) * r, s = Math.Sin(ang) * r;
                        dc.PushTransform(new MatrixTransform(new Matrix(c, s, -s, c, p.X, p.Y)));
                        dc.DrawGeometry(pb.Dots[lv], null, lb.Poly);
                        dc.Pop();
                        break;
                    }

                    case FxShape.Glyph:
                    {
                        string g = d.Glyphs;
                        char ch = g[(p.GlyphSeed + (int)(p.Age * 5)) % g.Length];
                        int key = ch * 16 + Math.Min(p.Color, 15);
                        if (!lb.Glyphs.TryGetValue(key, out FormattedText? ft))
                        {
                            ft = new FormattedText(ch.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                                   GlyphFace, 14, pb.Dots[Levels - 1], _dpi);
                            if (lb.Glyphs.Count > 400) lb.Glyphs.Clear();
                            lb.Glyphs[key] = ft;
                        }
                        double sc = Math.Max(0.3, r / 14.0);
                        dc.PushTransform(new MatrixTransform(sc, 0, 0, sc, p.X - ft.Width * sc * 0.5, p.Y - ft.Height * sc * 0.5));
                        dc.PushOpacity(a);
                        dc.DrawText(ft, new Point(0, 0));
                        dc.Pop();
                        dc.Pop();
                        break;
                    }
                }
            }
        }

        private static void DrawLinks(DrawingContext dc, FxLayer d, LayerBrushes lb, ReadOnlySpan<FxParticle> items, double b)
        {
            int n = items.Length;
            Span<double> al = stackalloc double[n];
            for (int i = 0; i < n; i++) al[i] = FxSimulation.AlphaAt(d, items[i]);

            double L = d.LinkDistance, L2 = L * L;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    double dx = items[i].X - items[j].X, dy = items[i].Y - items[j].Y;
                    double d2 = dx * dx + dy * dy;
                    if (d2 >= L2) continue;
                    double k = (1 - Math.Sqrt(d2) / L) * d.LinkAlpha * b * Math.Min(al[i], al[j]);
                    if (k < 0.03) continue;
                    dc.DrawLine(lb.Link[Lv(k)], new Point(items[i].X, items[i].Y), new Point(items[j].X, items[j].Y));
                }
            }
        }

        private void RenderSurface(DrawingContext dc, FxSurface s, SurfaceBrushes sb, int index, double w, double h)
        {
            double b = _brightness;
            double time = _sim.Time * s.Speed;

            switch (s.Kind)
            {
                case FxSurfaceKind.Sweep:
                {
                    double band = w * 0.42;
                    double t = (time * 0.22 + index * 0.37) % 1.7;     // 0‥1 cruza el panel; 1‥1.7 pausa
                    if (t > 1.0) break;
                    double x0 = -band + (w + band * 2) * t;
                    dc.PushOpacity(Math.Clamp(s.Alpha * b, 0, 1));
                    dc.PushTransform(new MatrixTransform(new Matrix(1, 0, -0.35, 1, 0.175 * h, 0)));
                    dc.DrawRectangle(sb.Sweep, null, new Rect(x0, -2, band, h + 4));
                    dc.Pop();
                    dc.Pop();
                    break;
                }

                case FxSurfaceKind.FrameComet:
                {
                    const double inset = 1.2;
                    double W = Math.Max(1, w - inset * 2), H = Math.Max(1, h - inset * 2);
                    double per = 2 * (W + H);
                    double head = (time * per / 7.0 + index * per * 0.31) % per;
                    double tail = per * 0.2;
                    const int segs = 16;
                    Point p0 = Perimeter(head, W, H, inset);
                    Point prev = p0;
                    for (int k = 1; k <= segs; k++)
                    {
                        Point cur = Perimeter(head - k * tail / segs, W, H, inset);
                        double la = s.Alpha * b * (1.0 - (k - 0.5) / segs);
                        if (la >= 0.03) dc.DrawLine(sb.Lines[Lv(la)], prev, cur);
                        prev = cur;
                    }
                    dc.PushOpacity(Math.Clamp(s.Alpha * b * 0.85, 0, 1));
                    dc.DrawEllipse(sb.Glow, null, p0, s.Width * 4.5, s.Width * 4.5);
                    dc.Pop();
                    break;
                }

                case FxSurfaceKind.Breath:
                {
                    double k = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(time * 2.0));
                    double la = s.Alpha * b * k;
                    if (la < 0.03) break;
                    var rect = new Rect(1.5, 1.5, Math.Max(1, w - 3), Math.Max(1, h - 3));
                    dc.DrawRoundedRectangle(null, sb.Thick[Lv(la * 0.35)], rect, 8, 8);
                    dc.DrawRoundedRectangle(null, sb.Lines[Lv(la)], rect, 8, 8);
                    break;
                }
            }
        }

        /// <summary>Punto del perímetro a una distancia <paramref name="dist"/> (se envuelve): arriba → derecha → abajo → izquierda.</summary>
        private static Point Perimeter(double dist, double W, double H, double inset)
        {
            double per = 2 * (W + H);
            double d = dist % per;
            if (d < 0) d += per;
            if (d < W) return new Point(inset + d, inset);
            d -= W;
            if (d < H) return new Point(inset + W, inset + d);
            d -= H;
            if (d < W) return new Point(inset + W - d, inset + H);
            d -= W;
            return new Point(inset, inset + H - d);
        }
    }
}
