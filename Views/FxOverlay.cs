using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>
    /// Dibuja un efecto del motor v2 (<see cref="FxSimulator"/>) con <see cref="DrawingContext"/>. La simulación vive en
    /// <see cref="FxSimulator"/> (pura y probada); aquí solo se dibuja y se gestiona el ciclo de vida: pausa si el panel no se
    /// ve, está tapado o hay modo juego (<see cref="FxThrottle"/>), y «dormir» tras un rato sin uso (ahorro de energía).
    /// Sin transformaciones ni objetos nuevos por partícula: pinceles y plumas se reutilizan (cachés acotadas).
    /// </summary>
    internal sealed class FxOverlay : FrameworkElement, IFxLayer
    {
        private const int AlphaLevels = 32;
        private const int MaxCached = 800;
        private const double IdleGraceSeconds = 10.0;
        private const double FadeSeconds = 1.5;
        private const double RecentUseSeconds = 2.0;

        private readonly FxSimulator _sim;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly double _minFrameSeconds;

        private double _last;
        private TimeSpan _lastRenderingTime = TimeSpan.MinValue;
        private bool _running, _stopped, _hooked, _suspended, _asleep;
        private bool _energySaver;
        private double _lastPoke;
        private double _awake = 1.0;

        private double _brightness = 1.0;
        private double _sizeScale = 1.0;
        private FxColor? _colorOverride;

        private readonly Dictionary<int, Brush> _solid = new Dictionary<int, Brush>();
        private readonly Dictionary<int, Brush> _glow = new Dictionary<int, Brush>();
        private readonly Dictionary<long, Pen> _pens = new Dictionary<long, Pen>();
        private readonly Dictionary<int, Brush> _curtainBrushes = new Dictionary<int, Brush>();
        private readonly Dictionary<int, Brush> _rayBrushes = new Dictionary<int, Brush>();
        private readonly Dictionary<FxBolt, Geometry> _boltShapes = new Dictionary<FxBolt, Geometry>();

        public FxOverlay(FxDefinition definition, int? seed = null)
        {
            Definition = definition;
            _sim = new FxSimulator(definition, seed);
            _minFrameSeconds = definition.SuggestedFrameSeconds;
            IsHitTestVisible = false;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += OnVisibleChanged;
        }

        public FxDefinition Definition { get; }
        UIElement IFxLayer.Visual => this;
        public bool Behind => Definition.Behind;

        /// <summary>
        /// Ajustes del usuario sobre el efecto: color (si se indica, sustituye el de todas las partículas y rayos), velocidad,
        /// densidad, brillo (0,2–2), tamaño (0,5–2,5) y viento (−1…1).
        /// </summary>
        public void ApplyTuning(Color? colorOverride, double speed, double density, double brightness, double size, double wind)
        {
            _sim.Speed = speed;
            _sim.Density = density;
            _sim.WindBias = wind;
            _brightness = AnimationThemes.ClampBrightness(brightness);
            _sizeScale = AnimationThemes.ClampSize(size);
            // El color del panel solo se aplica a los efectos que lo permiten («allowColor»): si no, aplastaría los colores
            // propios del efecto (el confeti multicolor, por ejemplo, quedaría de un solo tono).
            _colorOverride = Definition.AllowColor && colorOverride.HasValue
                ? new FxColor(colorOverride.Value.R, colorOverride.Value.G, colorOverride.Value.B)
                : (FxColor?)null;
            InvalidateVisual();
        }

        // ── Ahorro de energía y pausas (misma lógica que ParticleOverlay) ──────
        // IMPORTANTE: «_running» significa «queremos animar» y mantiene la suscripción a FxThrottle (que vigila cada segundo si
        // algo tapa el escritorio). Al pausar, tapar o dormir solo se suelta la suscripción a los fotogramas (_hooked). Si al
        // pausar se soltara también FxThrottle, nadie volvería a comprobar que el escritorio ya está libre y el efecto se
        // quedaría congelado al volver.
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
            _boltShapes.Clear();
            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
            IsVisibleChanged -= OnVisibleChanged;
        }

        // ── Ciclo de vida ──────────────────────────────────────────────────────
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!_stopped && IsVisible) StartLoop();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e) => StopLoop();   // CompositionTarget.Rendering es estático: hay que soltarlo

        private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_stopped) return;
            if ((bool)e.NewValue) StartLoop();
            else StopLoop();
        }

        private void StartLoop()
        {
            if (_running || _stopped) return;
            _running = true;                       // «queremos animar»
            ParticleOverlay.RunningCount++;
            FxThrottle.Acquire();
            FxThrottle.Changed += Reevaluate;
            if (_energySaver) _lastPoke = _clock.Elapsed.TotalSeconds;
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

        /// <summary>Si el escritorio está tapado o el usuario ausente, se deja de pedir fotogramas (WPF no renderiza nada).</summary>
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
                _last = _clock.Elapsed.TotalSeconds;   // evita un salto grande tras una pausa
                _lastRenderingTime = TimeSpan.MinValue;
                CompositionTarget.Rendering += OnFrame;
            }
            else
            {
                CompositionTarget.Rendering -= OnFrame;
            }
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            // WPF puede llamar varias veces por fotograma: solo se procesa una por tiempo de render.
            if (e is RenderingEventArgs re)
            {
                if (re.RenderingTime == _lastRenderingTime) return;
                _lastRenderingTime = re.RenderingTime;
            }

            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _last;
            double minFrame = Math.Max(Math.Max(_minFrameSeconds, FxThrottle.MinFrameSeconds), FxThrottle.UserMinFrameSeconds);
            // Modo ahorro: sin uso reciente, ni siquiera la lluvia o los rayos pasan de 30 fps.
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
                    // Totalmente desvanecido: se deja de pedir fotogramas (0 % de GPU) hasta el próximo Poke().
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
        }

        // ── Dibujado ───────────────────────────────────────────────────────────
        protected override void OnRender(DrawingContext dc)
        {
            if (_awake <= 0.001 || _sim.Width < 8 || _sim.Height < 8) return;
            if (_awake >= 0.999) { RenderCore(dc); return; }
            dc.PushOpacity(_awake);
            RenderCore(dc);
            dc.Pop();
        }

        private void RenderCore(DrawingContext dc)
        {
            if (_solid.Count > MaxCached || _glow.Count > MaxCached || _pens.Count > MaxCached)
            {
                _solid.Clear(); _glow.Clear(); _pens.Clear();   // caché acotada: se rehace sola
            }
            if (_curtainBrushes.Count > 64 || _rayBrushes.Count > 64) { _curtainBrushes.Clear(); _rayBrushes.Clear(); }

            double b = _brightness;
            double size = _sizeScale * (b > 1.0 ? 1.0 + 0.3 * (b - 1.0) : 1.0);   // con brillo alto, los puntos crecen un poco

            // 1) Destello de pantalla (rayos)
            double flash = _sim.FlashAlpha * b;
            if (flash > 0.01)
            {
                int lv = Level(flash);
                if (lv > 0)
                    dc.DrawRectangle(Solid(_colorOverride ?? _sim.FlashColor, lv), null, new Rect(0, 0, _sim.Width, _sim.Height));
            }

            // 2) Cortinas de aurora (fondo: por debajo de las partículas)
            ReadOnlySpan<FxCurtain> curtains = _sim.Curtains;
            if (curtains.Length > 0) RenderCurtains(dc, curtains, b);

            // 3) Partículas, en el orden de las capas
            ReadOnlySpan<FxSprite> sprites = _sim.Sprites;
            for (int i = 0; i < sprites.Length; i++)
            {
                ref readonly FxSprite s = ref sprites[i];
                int lv = Level(s.Alpha * b);
                if (lv == 0) continue;
                DrawSprite(dc, in s, _colorOverride ?? new FxColor(s.R, s.G, s.B), lv, s.Size * size, s.Alpha * b);
            }

            // 4) Rayos
            IReadOnlyList<FxBolt> bolts = _sim.Bolts;
            PruneBoltShapes(bolts);
            for (int i = 0; i < bolts.Count; i++)
            {
                FxBolt bolt = bolts[i];
                double a = bolt.Alpha * Math.Min(1.0, b);
                if (a < 0.02) continue;

                Geometry shape = ShapeFor(bolt);
                FxColor color = _colorOverride ?? bolt.Color;
                double w = bolt.Width * _sizeScale;
                StrokeShape(dc, shape, color, a * 0.18, w * 7);                       // halo ancho y suave
                StrokeShape(dc, shape, color, a * 0.40, w * 2.8);                     // halo medio
                StrokeShape(dc, shape, Lighten(color), a, w);                         // núcleo casi blanco
            }
        }

        // ── Cortinas de aurora ─────────────────────────────────────────────────
        // Mismo dibujado que la aurora del motor antiguo: un cuerpo suave (polígono ondulado con degradado vertical) y, encima,
        // unos pocos rayos anchos de bordes difusos que cambian de brillo despacio. Se rehace la forma en cada fotograma
        // (la aurora va a 20 fps, así que el coste es bajo).
        private void RenderCurtains(DrawingContext dc, ReadOnlySpan<FxCurtain> curtains, double brightness)
        {
            double w = _sim.Width, h = _sim.Height;
            double segStep = Math.Max(10, w / 48);
            int rays = (int)Math.Clamp(w / 48, 6, 36);
            double slot = w / rays;

            for (int i = 0; i < curtains.Length; i++)
            {
                ref readonly FxCurtain c = ref curtains[i];
                double layerAlpha = c.Alpha * brightness * (0.85 + 0.15 * Math.Sin(c.Phase * 0.7));
                if (layerAlpha < 0.02) continue;

                double H = c.Height * _sizeScale, A = c.Amplitude * _sizeScale, baseY = c.BaseY, phase = c.Phase;
                FxColor color = CurtainColor(in c);

                // 1) Cuerpo suave
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    bool first = true;
                    for (double x = -segStep; x <= w + segStep; x += segStep)
                    {
                        double top = baseY
                                     - H * (0.50 + 0.18 * Math.Sin(x * 0.010 + phase))
                                     + A * Math.Sin(x * 0.017 + phase * 1.7)
                                     + 0.5 * A * Math.Sin(x * 0.041 - phase * 0.9);
                        var pt = new Point(x, top);
                        if (first) { ctx.BeginFigure(pt, true, true); first = false; }
                        else ctx.LineTo(pt, true, true);
                    }
                    for (double x = w + segStep; x >= -segStep; x -= segStep)
                        ctx.LineTo(new Point(x, baseY + H * 0.12 + 0.6 * A * Math.Sin(x * 0.013 + phase * 1.2)), true, true);
                }
                geo.Freeze();
                dc.PushOpacity(Math.Clamp(layerAlpha * 0.55, 0, 1));
                dc.DrawGeometry(CurtainBrush(color), null, geo);
                dc.Pop();

                if (!c.Rays) continue;

                // 2) Rayos anchos y difusos
                Brush rayBrush = RayBrush(color);
                for (int k = 0; k < rays; k++)
                {
                    double seed = Hash(k + c.Index * 101);
                    double shimmer = 0.5 + 0.5 * Math.Sin(phase * 1.1 + k * 2.3 + c.Index * 1.7);
                    double I = 0.30 + 0.70 * shimmer * (0.5 + 0.5 * seed);
                    double cx = (k + 0.5) * slot + (seed - 0.5) * slot * 0.9 + Math.Sin(phase * 0.5 + k * 1.7) * 6;
                    double rw = slot * (0.9 + 0.5 * Hash(k * 7 + c.Index));
                    double sway = A * Math.Sin(cx * 0.017 + phase * 1.7);
                    double bottom = baseY + H * 0.10 + 0.6 * sway;
                    double top = baseY - H * (0.40 + 0.60 * I) + sway;
                    double hh = bottom - top;
                    if (hh < 2) continue;

                    // El rectángulo se extiende por encima y por debajo de la cortina: el degradado radial lo apaga antes del borde.
                    double padTop = hh * 0.25, padBottom = hh * 0.45;
                    dc.PushOpacity(Math.Clamp(layerAlpha * 0.60 * I, 0, 1));
                    dc.DrawRectangle(rayBrush, null, new Rect(cx - rw * 0.7, top - padTop, rw * 1.4, hh + padTop + padBottom));
                    dc.Pop();
                }
            }
        }

        /// <summary>Con un color forzado por el usuario, las cortinas alternan ese color y su matiz girado 55°.</summary>
        private FxColor CurtainColor(in FxCurtain c) =>
            _colorOverride is FxColor ov ? (c.Tone % 2 == 0 ? ov : ov.RotateHue(55)) : c.Color;

        private static double Hash(int n)
        {
            double s = Math.Sin(n * 12.9898) * 43758.5453;
            return s - Math.Floor(s);   // 0..1 determinista
        }

        private static int RgbKey(FxColor c) => (c.R << 16) | (c.G << 8) | c.B;

        private Brush CurtainBrush(FxColor c)
        {
            int key = RgbKey(c);
            if (_curtainBrushes.TryGetValue(key, out Brush? cached)) return cached;
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0,   c.R, c.G, c.B), 0.00));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(95,  c.R, c.G, c.B), 0.45));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(235, c.R, c.G, c.B), 0.88));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0,   c.R, c.G, c.B), 1.00));
            g.Freeze();
            _curtainBrushes[key] = g;
            return g;
        }

        private Brush RayBrush(FxColor c)
        {
            int key = RgbKey(c);
            if (_rayBrushes.TryGetValue(key, out Brush? cached)) return cached;
            var g = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.5),
                GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(230, c.R, c.G, c.B), 0.00));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(120, c.R, c.G, c.B), 0.40));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(35,  c.R, c.G, c.B), 0.75));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0,   c.R, c.G, c.B), 1.00));
            g.Freeze();
            _rayBrushes[key] = g;
            return g;
        }

        private void DrawSprite(DrawingContext dc, in FxSprite s, FxColor color, int level, double size, double alpha)
        {
            var center = new Point(s.X, s.Y);
            double dx = Math.Cos(s.Rotation), dy = Math.Sin(s.Rotation);
            double rx = Math.Max(0.5, size / 2);                                   // semieje horizontal
            double ry = s.Aspect > 0.01 ? Math.Max(0.5, rx / s.Aspect) : rx;       // semieje vertical (aspect = ancho / alto)

            if (s.Halo > 0)
            {
                // Halo suave detrás de la partícula (brasas, luciérnagas, estrellas…).
                int hl = Level(alpha * s.HaloAlpha);
                if (hl > 0)
                {
                    double hr = Math.Max(1.0, size * s.Halo / 2);
                    dc.DrawEllipse(Glow(color, hl), null, center, hr, hr * ry / rx);
                }
            }

            switch (s.Shape)
            {
                case FxShape.Glow:
                    dc.DrawEllipse(Glow(color, level), null, center, Math.Max(1.0, rx), Math.Max(1.0, ry));
                    break;

                case FxShape.Ring:
                    dc.DrawEllipse(null, PenFor(color, level, Math.Max(1.0, size * 0.12), PenLineCap.Flat), center, rx, ry);
                    break;

                case FxShape.Bubble:
                {
                    // Aro fino y un destello de luz arriba a la izquierda.
                    dc.DrawEllipse(null, PenFor(color, level, 1.0, PenLineCap.Round), center, rx, rx);
                    double hr = rx * 0.18 + 0.4;
                    dc.DrawEllipse(Solid(color, level), null, new Point(s.X - rx * 0.35, s.Y - rx * 0.35), hr, hr);
                    break;
                }

                case FxShape.Streak:
                {
                    // La cabeza está en la posición de la partícula y la estela queda detrás (según su dirección).
                    double len = size * (s.Stretch > 0 ? s.Stretch : 2.0);
                    double thick = Math.Max(1.0, size);
                    var tail = new Point(s.X - dx * len, s.Y - dy * len);
                    if (s.Tail)
                    {
                        // Estela que se desvanece: tres tramos más claros y finos cuanto más lejos de la cabeza.
                        var far = new Point(s.X - dx * len * 2 / 3, s.Y - dy * len * 2 / 3);
                        var near = new Point(s.X - dx * len / 3, s.Y - dy * len / 3);
                        dc.DrawLine(PenFor(color, Math.Max(1, level / 4), thick * 0.6, PenLineCap.Round), tail, far);
                        dc.DrawLine(PenFor(color, Math.Max(1, level / 2), thick * 0.8, PenLineCap.Round), far, near);
                        dc.DrawLine(PenFor(color, level, thick, PenLineCap.Round), near, center);
                    }
                    else dc.DrawLine(PenFor(color, level, thick, PenLineCap.Round), tail, center);
                    break;
                }

                case FxShape.Square:
                {
                    // Una pastilla que gira: se dibuja como una línea gruesa de extremos planos (sin transformaciones).
                    // El grosor oscila con el giro para dar la sensación de que se voltea en el aire.
                    double flutter = 0.35 + 0.65 * Math.Abs(Math.Cos(s.Rotation * 2));
                    double len = size * 1.6;
                    var a = new Point(s.X - dx * len / 2, s.Y - dy * len / 2);
                    var c = new Point(s.X + dx * len / 2, s.Y + dy * len / 2);
                    dc.DrawLine(PenFor(color, level, Math.Max(1.0, size * 0.9 * flutter), PenLineCap.Flat), a, c);
                    break;
                }

                case FxShape.Petal:
                {
                    // Una cápsula de largo «size» y grosor 0,55 × «size» (la elipse 1 : 0,55 del motor antiguo, sin transformaciones).
                    double thick = Math.Max(1.0, size * 0.55);
                    double len = Math.Max(0.0, size - thick);
                    var a = new Point(s.X - dx * len / 2, s.Y - dy * len / 2);
                    var c = new Point(s.X + dx * len / 2, s.Y + dy * len / 2);
                    dc.DrawLine(PenFor(color, level, thick, PenLineCap.Round), a, c);
                    break;
                }

                case FxShape.Star:
                {
                    // Destello en cruz: dos líneas que se cortan en el centro.
                    double half = size / 2;
                    Pen pen = PenFor(color, level, Math.Max(1.0, size * 0.12), PenLineCap.Round);
                    dc.DrawLine(pen, new Point(s.X - dx * half, s.Y - dy * half), new Point(s.X + dx * half, s.Y + dy * half));
                    dc.DrawLine(pen, new Point(s.X + dy * half, s.Y - dx * half), new Point(s.X - dy * half, s.Y + dx * half));
                    break;
                }

                default:   // Circle
                    dc.DrawEllipse(Solid(color, level), null, center, rx, ry);
                    break;
            }
        }

        // ── Rayos: la forma se construye una vez por rayo y solo cambia su opacidad ──
        private Geometry ShapeFor(FxBolt bolt)
        {
            if (_boltShapes.TryGetValue(bolt, out Geometry? cached)) return cached;

            var geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                AddPolyline(ctx, bolt.Main);
                foreach (FxPoint[] branch in bolt.Branches) AddPolyline(ctx, branch);
            }
            geometry.Freeze();
            _boltShapes[bolt] = geometry;
            return geometry;
        }

        private static void AddPolyline(StreamGeometryContext ctx, FxPoint[] points)
        {
            if (points.Length < 2) return;
            ctx.BeginFigure(new Point(points[0].X, points[0].Y), false, false);
            for (int i = 1; i < points.Length; i++) ctx.LineTo(new Point(points[i].X, points[i].Y), true, true);
        }

        private void PruneBoltShapes(IReadOnlyList<FxBolt> alive)
        {
            if (_boltShapes.Count == 0) return;
            List<FxBolt>? dead = null;
            foreach (FxBolt known in _boltShapes.Keys)
            {
                bool found = false;
                for (int i = 0; i < alive.Count; i++) if (ReferenceEquals(alive[i], known)) { found = true; break; }
                if (!found) (dead ??= new List<FxBolt>()).Add(known);
            }
            if (dead != null) foreach (FxBolt d in dead) _boltShapes.Remove(d);
        }

        private void StrokeShape(DrawingContext dc, Geometry shape, FxColor color, double alpha, double thickness)
        {
            int lv = Level(alpha);
            if (lv == 0) return;
            dc.DrawGeometry(null, PenFor(color, lv, thickness, PenLineCap.Round), shape);
        }

        private static FxColor Lighten(FxColor c) =>
            new FxColor((byte)(c.R + (255 - c.R) * 6 / 10), (byte)(c.G + (255 - c.G) * 6 / 10), (byte)(c.B + (255 - c.B) * 6 / 10));

        // ── Cachés de pinceles y plumas (color a 5 bits por canal, opacidad a 32 niveles) ──
        private static int Level(double alpha) => (int)Math.Round(Math.Clamp(alpha, 0.0, 1.0) * AlphaLevels);

        private static int ColorKey(FxColor c, int level) => ((c.R >> 3) << 16) | ((c.G >> 3) << 11) | ((c.B >> 3) << 6) | level;
        private static byte Quantize(byte v) => (byte)(((v >> 3) * 255) / 31);
        private static byte AlphaByte(int level) => (byte)Math.Round(255.0 * level / AlphaLevels);

        private Brush Solid(FxColor c, int level)
        {
            int key = ColorKey(c, level);
            if (_solid.TryGetValue(key, out Brush? cached)) return cached;
            var brush = new SolidColorBrush(Color.FromArgb(AlphaByte(level), Quantize(c.R), Quantize(c.G), Quantize(c.B)));
            brush.Freeze();
            _solid[key] = brush;
            return brush;
        }

        private Brush Glow(FxColor c, int level)
        {
            int key = ColorKey(c, level);
            if (_glow.TryGetValue(key, out Brush? cached)) return cached;
            byte r = Quantize(c.R), g = Quantize(c.G), bl = Quantize(c.B);
            byte a = AlphaByte(level);
            var brush = new RadialGradientBrush();   // centro (0,5; 0,5) y radio 0,5 por defecto: llena la elipse que se dibuja
            // Mismo perfil que el halo del motor antiguo: centro opaco, codo hacia el 43 % a un tercio del radio y borde transparente.
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(a, r, g, bl), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(a * 110 / 255), r, g, bl), 0.35));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, r, g, bl), 1.0));
            brush.Freeze();
            _glow[key] = brush;
            return brush;
        }

        private Pen PenFor(FxColor c, int level, double thickness, PenLineCap cap)
        {
            int thick2 = (int)Math.Min(1000000, Math.Round(Math.Max(0.5, thickness) * 2));   // grosor a pasos de 0,5 px
            long key = ((long)ColorKey(c, level) << 24) | ((long)(int)cap << 22) | (long)thick2;
            if (_pens.TryGetValue(key, out Pen? cached)) return cached;
            var pen = new Pen(Solid(c, level), thick2 / 2.0) { StartLineCap = cap, EndLineCap = cap, LineJoin = PenLineJoin.Round };
            pen.Freeze();
            _pens[key] = pen;
            return pen;
        }
    }
}
