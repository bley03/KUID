using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>
    /// Regula el coste de TODAS las capas de partículas a la vez (un solo temporizador de 1 s, solo mientras haya alguna en marcha):
    ///  • si una ventana maximizada o a pantalla completa tapa el monitor del panel, esa animación se DETIENE del todo (0 % de GPU);
    ///  • con el equipo sin enchufar: 30 fps;
    ///  • usuario inactivo más de 2 min: 15 fps; más de 5 min: se detienen todas.
    /// Se reanudan solas (como máximo 1 s después de destapar el escritorio o de mover el ratón).
    /// </summary>
    internal static class FxThrottle
    {
        [StructLayout(LayoutKind.Sequential)] private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder text, int count);

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        private static DispatcherTimer? _timer;
        private static int _users;

        public static event Action? Changed;

        public static double MinFrameSeconds { get; private set; } = 0.0145;   // ≈ 68 fps de tope
        /// <summary>Partículas y efectos ambientales detenidos: usuario ausente, o perfil Gaming (sin efectos ambientales).</summary>
        public static bool Paused { get; private set; }

        /// <summary>Solo «usuario ausente». Lo que se conserva en Gaming (borde animado, acabados de color) mira ésta y no <see cref="Paused"/>.</summary>
        public static bool IdlePaused { get; private set; }

        /// <summary>Intervalo mínimo entre fotogramas elegido por el usuario (0 = sin tope propio). Se suma a los límites por efecto y por batería.</summary>
        public static double UserMinFrameSeconds { get; private set; }

        /// <summary>30 → tope de 30 fps; cualquier otro valor → automático. Los umbrales van algo por debajo del intervalo exacto (el refresco llega en múltiplos de 16,7 ms).</summary>
        public static void ApplyFpsCap(int cap) => UserMinFrameSeconds = cap == 30 ? 0.028 : 0.0;
        public static IntPtr CoveredMonitor { get; private set; }

        public static void Acquire()
        {
            if (++_users != 1) return;
            PerformanceState.Changed += OnPlanChanged;   // al cambiar de perfil, el ritmo y las pausas se reajustan al instante
            Update();
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, _) => Update();
            _timer.Start();
        }

        public static void Release()
        {
            if (_users <= 0) return;
            if (--_users > 0) return;
            PerformanceState.Changed -= OnPlanChanged;
            _timer?.Stop();
            _timer = null;
        }

        /// <summary>¿Hay una ventana maximizada/pantalla completa encima del monitor donde está este elemento?</summary>
        public static bool IsCovered(Visual v)
        {
            if (CoveredMonitor == IntPtr.Zero) return false;
            if (PresentationSource.FromVisual(v) is not HwndSource src) return false;
            return MonitorFromWindow(src.Handle, MONITOR_DEFAULTTONEAREST) == CoveredMonitor;
        }

        private static double IdleSeconds()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref info)) return 0;
            return unchecked((uint)Environment.TickCount - info.dwTime) / 1000.0;
        }

        private static IntPtr FindCoveredMonitor()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || IsIconic(fg)) return IntPtr.Zero;

            var cls = new StringBuilder(64);
            GetClassName(fg, cls, cls.Capacity);
            string c = cls.ToString();
            if (c is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return IntPtr.Zero;   // el propio escritorio / barra

            IntPtr mon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
            if (mon == IntPtr.Zero) return IntPtr.Zero;
            if (IsZoomed(fg)) return mon;

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi) || !GetWindowRect(fg, out RECT r)) return IntPtr.Zero;
            bool full = r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top
                     && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
            return full ? mon : IntPtr.Zero;
        }

        private static void OnPlanChanged(PerformancePlan _) => Update();

        private static void Update()
        {
            double idle = IdleSeconds();
            bool onBattery = SystemParameters.PowerLineStatus == PowerLineStatus.Offline;
            PerformancePlan plan = PerformanceState.Current;
            bool idlePaused = idle > 300;
            bool paused = idlePaused || !plan.AmbientFx;   // ausente, o perfil sin efectos ambientales (Gaming)
            IntPtr covered = FindCoveredMonitor();

            double planMin = plan.FpsCap == 30 ? 0.028 : 0.0;   // Ahorro y Gaming: 30 fps (umbral algo por debajo de 33 ms)
            MinFrameSeconds = Math.Max(planMin, idle > 120 ? 1.0 / 15 : onBattery ? 1.0 / 30 : 0.0145);

            bool changed = paused != Paused || idlePaused != IdlePaused || covered != CoveredMonitor;
            IdlePaused = idlePaused;
            Paused = paused;
            CoveredMonitor = covered;
            if (changed) Changed?.Invoke();
        }
    }

    /// <summary>
    /// Capa transparente que dibuja un <see cref="ParticleField"/> encima del panel.
    /// Se sincroniza con el refresco de la pantalla (CompositionTarget.Rendering, ~60 fps, con tope para monitores de alta tasa),
    /// usa pinceles congelados reutilizados y se pausa sola cuando no es visible. No captura el ratón.
    /// </summary>
    internal sealed class ParticleOverlay : FrameworkElement, IFxLayer
    {
        private const int Levels = 12;

        private readonly ParticleField _field;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _last;
        private TimeSpan _lastRenderingTime = TimeSpan.MinValue;
        private bool _running;
        private bool _stopped;
        private bool _sizeLogged;

        // ── Modo ahorro: se desvanece y se detiene tras unos segundos sin interacción; Poke() la despierta ──
        private const double IdleGraceSeconds = 10.0;   // sin ratón sobre el panel antes de empezar a dormir
        private const double FadeSeconds      = 1.5;    // duración del desvanecimiento (y del despertar)
        private const double RecentUseSeconds = 2.0;    // mientras hay uso reciente, los efectos rápidos mantienen su ritmo pleno
        private bool   _energySaver;
        private double _lastPoke;                       // reloj local (s) de la última interacción
        private double _awake = 1.0;                    // 0 = dormida, 1 = plena
        private bool   _asleep;
        private bool   _suspended;                      // el panel está invisible (modo Fantasma al 0 %): no se anima

        /// <summary>Capas de partículas en marcha / de ellas, dormidas por el modo ahorro. Datos reales para la página Rendimiento.</summary>
        internal static int RunningCount, SleepingCount;

        private Color _color = Colors.White;
        private double _brightness = 1.0;
        private double _sizeScale = 1.0;
        private bool _hasBrushes;
        private readonly Brush[] _dots  = new Brush[Levels];
        private readonly Pen[]   _lines = new Pen[Levels];
        private readonly Pen[]   _thick = new Pen[Levels];
        private Brush _blob = Brushes.Transparent;
        private Brush _auroraA = Brushes.Transparent;
        private Brush _auroraB = Brushes.Transparent;
        private Brush[] _curtains = Array.Empty<Brush>();   // un pincel por capa de aurora
        private Brush[] _rays = Array.Empty<Brush>();       // pincel de rayo (difuso en todas direcciones) por capa
        private string _layerColors = string.Empty;

        public ParticleOverlay(ParticleKind kind)
        {
            _field = new ParticleField(kind);
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
            UseLayoutRounding = false;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += OnVisibleChanged;
        }

        /// <summary>
        /// Aplica color, velocidad, densidad, brillo (0.2–2), tamaño (0.5–2.5) y viento (-1…1).
        /// Se puede llamar en caliente (el diálogo lo hace al arrastrar los deslizadores).
        /// </summary>
        public void Configure(Color color, double speed, double density,
                              double brightness = 1.0, double size = 1.0, double wind = 0.0,
                              string layerColors = "")
        {
            _field.Speed = speed;
            _field.Density = density;
            _field.Wind = wind;
            _brightness = AnimationThemes.ClampBrightness(brightness);
            _sizeScale  = AnimationThemes.ClampSize(size);

            string layers = AnimationThemes.NormalizeColorList(layerColors);
            if (!_hasBrushes || color != _color || layers != _layerColors)
            {
                _color = color;
                _layerColors = layers;
                BuildBrushes(color);
            }
            InvalidateVisual();
        }

        /// <summary>Activa o desactiva el modo ahorro (ver <see cref="Poke"/>). Desactivado = comportamiento de siempre.</summary>
        public void SetEnergySaver(bool on)
        {
            if (_energySaver == on) return;
            _energySaver = on;
            _lastPoke = _clock.Elapsed.TotalSeconds;
            if (!on) { _awake = 1.0; Wake(); }
        }

        /// <summary>Avisa de que el usuario está usando el panel (ratón encima): despierta la animación si dormía. Es barato: una lectura de reloj.</summary>
        public void Poke()
        {
            _lastPoke = _clock.Elapsed.TotalSeconds;
            if (_asleep) Wake();
        }

        /// <summary>Pausa o reanuda la animación porque el panel está (o deja de estar) invisible. Invisible = 0 % de GPU.</summary>
        public void Suspend(bool on)
        {
            if (_suspended == on) return;
            _suspended = on;
            if (_running && !_stopped) Reevaluate();
        }

        private void Wake()
        {
            if (_asleep) { _asleep = false; SleepingCount--; }
            if (_running && !_stopped) Reevaluate();
        }

        /// <summary>Detiene la animación de forma definitiva. Idempotente.</summary>
        public void Stop()
        {
            if (_stopped) return;
            _stopped = true;
            StopLoop();
            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
            IsVisibleChanged -= OnVisibleChanged;
        }

        private bool _hooked;   // ¿estamos suscritos a CompositionTarget.Rendering?

        /// <summary>
        /// Ritmo de dibujo según el efecto. Lo que se mueve despacio se ve igual de fluido a menos fotogramas, y cada
        /// fotograma de una ventana transparente cuesta GPU: lluvia y meteoros (rápidos) a 60 fps; aurora (casi imperceptible
        /// el movimiento, < 1 px por fotograma) a 20 fps; el resto a 30 fps. Los umbrales van algo por debajo del intervalo
        /// exacto porque el refresco llega en múltiplos de 16,7 ms.
        /// </summary>
        private static double KindMinFrameSeconds(ParticleKind kind) => kind switch
        {
            ParticleKind.Rain    => 0.0145,   // 60 fps
            ParticleKind.Meteors => 0.0145,   // 60 fps
            ParticleKind.Aurora  => 0.046,    // 20 fps
            ParticleKind.Bokeh   => 0.046,    // 20 fps (deriva muy lenta)
            ParticleKind.Fog     => 0.046,    // 20 fps
            _                    => 0.028     // 30 fps
        };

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
            RunningCount++;
            FxThrottle.Acquire();
            FxThrottle.Changed += Reevaluate;
            Reevaluate();
        }

        private void StopLoop()
        {
            if (!_running) return;
            _running = false;
            RunningCount--;
            if (_asleep) { _asleep = false; SleepingCount--; }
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
                CompositionTarget.Rendering += OnFrame;
            }
            else
            {
                CompositionTarget.Rendering -= OnFrame;
            }
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            // El evento puede llegar más de una vez por fotograma con el mismo RenderingTime.
            if (e is RenderingEventArgs re)
            {
                if (re.RenderingTime == _lastRenderingTime) return;
                _lastRenderingTime = re.RenderingTime;
            }

            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _last;
            double minFrame = Math.Max(Math.Max(KindMinFrameSeconds(_field.Kind), FxThrottle.MinFrameSeconds), FxThrottle.UserMinFrameSeconds);
            // Modo ahorro: sin uso reciente, ni siquiera lluvia o meteoros pasan de 30 fps.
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
                    // Totalmente desvanecida: se deja de pedir fotogramas (0 % de GPU) hasta el próximo Poke().
                    _asleep = true;
                    SleepingCount++;
                    Hook(false);
                    InvalidateVisual();
                    return;
                }
            }
            else if (_awake < 1.0) _awake = 1.0;

            _field.Step(dt);
            InvalidateVisual();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            _field.Resize(sizeInfo.NewSize.Width, sizeInfo.NewSize.Height);

            if (!_sizeLogged && sizeInfo.NewSize.Width > 0)
            {
                _sizeLogged = true;   // una sola vez: sirve para diagnosticar «no se ve nada»
                Logger.Info($"Partículas {_field.Kind}: capa {sizeInfo.NewSize.Width:0}×{sizeInfo.NewSize.Height:0}, {_field.Count} partículas, visible={IsVisible}.");
            }
        }

        private void BuildBrushes(Color c)
        {
            for (int i = 0; i < Levels; i++)
            {
                byte a = (byte)(255 * (i + 1) / Levels);
                var brush = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
                brush.Freeze();
                _dots[i] = brush;

                var pen = new Pen(brush, 1.0) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                pen.Freeze();
                _lines[i] = pen;

                var thick = new Pen(brush, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                thick.Freeze();
                _thick[i] = thick;
            }

            // Halo suave: centro opaco → borde transparente, con un codo para que no se vea «plano».
            var blob = new RadialGradientBrush();
            blob.GradientStops.Add(new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 0.0));
            blob.GradientStops.Add(new GradientStop(Color.FromArgb(110, c.R, c.G, c.B), 0.35));
            blob.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1.0));
            blob.Freeze();
            _blob = blob;

            // Aurora: cortinas con degradado vertical (transparente arriba → brillo cerca del borde inferior → se apaga).
            _auroraA = BuildCurtain(c);
            _auroraB = BuildCurtain(RotateHue(c, 55));

            // Capas personalizadas (hasta 5 colores): cada cortina usa el suyo, en orden. Sin lista: dos tonos automáticos.
            if (_layerColors.Length > 0)
            {
                string[] parts = _layerColors.Split(',');
                _curtains = new Brush[parts.Length];
                _rays = new Brush[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    var col = (Color)ColorConverter.ConvertFromString(parts[i]);
                    _curtains[i] = BuildCurtain(col);
                    _rays[i] = BuildRay(col);
                }
            }
            else
            {
                _curtains = new[] { _auroraA, _auroraB };
                _rays = new[] { BuildRay(c), BuildRay(RotateHue(c, 55)) };
            }

            _hasBrushes = true;
        }

        /// <summary>Rayo: degradado radial dentro de su rectángulo → se difumina en las 4 direcciones (sin bordes rectos).</summary>
        private static Brush BuildRay(Color c)
        {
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
            return g;
        }

        private static Brush BuildCurtain(Color c)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0,   c.R, c.G, c.B), 0.00));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(95,  c.R, c.G, c.B), 0.45));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(235, c.R, c.G, c.B), 0.88));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0,   c.R, c.G, c.B), 1.00));
            g.Freeze();
            return g;
        }

        private static Color RotateHue(Color c, double degrees)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double d = max - min, h = 0;
            if (d > 1e-9)
            {
                if (max == r)      h = 60 * (((g - b) / d) % 6);
                else if (max == g) h = 60 * ((b - r) / d + 2);
                else               h = 60 * ((r - g) / d + 4);
            }
            if (h < 0) h += 360;
            double s = max <= 0 ? 0 : d / max, v = max;
            h = (h + degrees) % 360;
            if (h < 0) h += 360;

            double cc = v * s, x = cc * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - cc;
            double rr, gg, bb;
            if      (h < 60)  { rr = cc; gg = x;  bb = 0;  }
            else if (h < 120) { rr = x;  gg = cc; bb = 0;  }
            else if (h < 180) { rr = 0;  gg = cc; bb = x;  }
            else if (h < 240) { rr = 0;  gg = x;  bb = cc; }
            else if (h < 300) { rr = x;  gg = 0;  bb = cc; }
            else              { rr = cc; gg = 0;  bb = x;  }
            return Color.FromRgb((byte)Math.Round((rr + m) * 255), (byte)Math.Round((gg + m) * 255), (byte)Math.Round((bb + m) * 255));
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!_hasBrushes || _awake <= 0.001) return;
            if (_awake >= 0.999) { RenderCore(dc); return; }
            dc.PushOpacity(_awake);   // desvanecimiento / despertar del modo ahorro
            RenderCore(dc);
            dc.Pop();
        }

        private void RenderCore(DrawingContext dc)
        {
            if (!_hasBrushes) return;

            ReadOnlySpan<Particle> items = _field.Particles;
            ParticleKind kind = _field.Kind;

            double b = _brightness;
            double grow = b > 1 ? 1 + 0.3 * (b - 1) : 1;     // por encima de 100 % también «crecen» un poco
            double sz = _sizeScale * grow;

            if (kind == ParticleKind.Aurora)
            {
                RenderAurora(dc, items, b);
                return;
            }

            double wind = _field.Wind;

            for (int i = 0; i < items.Length; i++)
            {
                ref readonly Particle p = ref items[i];
                double a = Math.Clamp(p.Alpha * b, 0, 1);
                if (a < 0.03) continue;

                int lv = Math.Clamp((int)(a * Levels), 0, Levels - 1);

                switch (kind)
                {
                    case ParticleKind.Rain:
                    {
                        double len = p.Size * sz;
                        double vx = p.VX + wind * 140;
                        dc.DrawLine(p.Size > 13 ? _thick[lv] : _lines[lv],
                                    new Point(p.X, p.Y),
                                    new Point(p.X - vx / p.VY * len, p.Y - len));
                        break;
                    }

                    case ParticleKind.Snow:
                    {
                        double r = p.Size * sz;
                        if (p.Size > 2.6)
                        {
                            dc.PushOpacity(a * 0.28);
                            dc.DrawEllipse(_blob, null, new Point(p.X, p.Y), r * 2.6, r * 2.6);
                            dc.Pop();
                        }
                        dc.DrawEllipse(_dots[lv], null, new Point(p.X, p.Y), r, r);
                        break;
                    }

                    case ParticleKind.Embers:
                    {
                        double flick = 0.82 + 0.18 * Math.Sin(p.Phase * 5);
                        double r = p.Size * sz;
                        dc.PushOpacity(Math.Clamp(a * 0.40 * flick, 0, 1));
                        dc.DrawEllipse(_blob, null, new Point(p.X, p.Y), r * 3.4, r * 3.4);
                        dc.Pop();
                        int l2 = Math.Clamp((int)(Math.Clamp(a * flick, 0, 1) * Levels), 0, Levels - 1);
                        dc.DrawEllipse(_dots[l2], null, new Point(p.X, p.Y), r, r);
                        break;
                    }

                    case ParticleKind.Starfield:
                    {
                        double r = p.Size * sz;
                        if (p.Size > 1.3)
                        {
                            dc.PushOpacity(a * 0.30);
                            dc.DrawEllipse(_blob, null, new Point(p.X, p.Y), r * 3.6, r * 3.6);
                            dc.Pop();
                        }
                        dc.DrawEllipse(_dots[lv], null, new Point(p.X, p.Y), r, r);
                        if (p.Size > 1.6 && a > 0.65)   // destello en cruz de las estrellas grandes
                        {
                            double L = r * 3.2;
                            dc.DrawLine(_lines[lv], new Point(p.X - L, p.Y), new Point(p.X + L, p.Y));
                            dc.DrawLine(_lines[lv], new Point(p.X, p.Y - L), new Point(p.X, p.Y + L));
                        }
                        break;
                    }

                    case ParticleKind.Fireflies:
                    {
                        double r = p.Size * sz;
                        dc.PushOpacity(a * 0.60);
                        dc.DrawEllipse(_blob, null, new Point(p.X, p.Y), r * 6, r * 6);
                        dc.Pop();
                        dc.DrawEllipse(_dots[lv], null, new Point(p.X, p.Y), r * 0.9, r * 0.9);
                        break;
                    }

                    case ParticleKind.Bubbles:
                    {
                        double r = p.Size * sz;
                        dc.DrawEllipse(_dots[0], _lines[lv], new Point(p.X, p.Y), r, r);          // aro + relleno casi invisible
                        dc.DrawEllipse(_dots[lv], null,
                                       new Point(p.X - r * 0.35, p.Y - r * 0.35), r * 0.18 + 0.4, r * 0.18 + 0.4);   // brillo
                        break;
                    }

                    case ParticleKind.Meteors:
                    {
                        if (p.Phase < 0.5) break;                       // esperando
                        double vl = Math.Sqrt(p.VX * p.VX + p.VY * p.VY);
                        if (vl < 1) break;
                        double len = p.Size * sz;
                        double ux = -p.VX / vl * len, uy = -p.VY / vl * len;
                        var head = new Point(p.X, p.Y);
                        var t1 = new Point(p.X + ux * 0.33, p.Y + uy * 0.33);
                        var t2 = new Point(p.X + ux * 0.66, p.Y + uy * 0.66);
                        var t3 = new Point(p.X + ux,        p.Y + uy);
                        dc.DrawLine(_thick[lv], head, t1);
                        dc.DrawLine(_lines[lv * 11 / 20], t1, t2);      // cola que se desvanece en 3 tramos
                        dc.DrawLine(_lines[lv / 4], t2, t3);
                        dc.PushOpacity(a * 0.6);
                        dc.DrawEllipse(_blob, null, head, 5 * sz, 5 * sz);
                        dc.Pop();
                        dc.DrawEllipse(_dots[lv], null, head, 1.5 * sz, 1.5 * sz);
                        break;
                    }

                    case ParticleKind.Petals:
                    {
                        double r = p.Size * sz;
                        double ang = (Math.Sin(p.Phase) * 0.7 + p.Life) * 180 / Math.PI;
                        dc.PushTransform(new RotateTransform(ang, p.X, p.Y));
                        dc.DrawEllipse(_dots[lv], null, new Point(p.X, p.Y), r, r * 0.55);
                        dc.Pop();
                        break;
                    }

                    case ParticleKind.Bokeh:
                    {
                        double r = p.Size * sz;
                        dc.PushOpacity(a);
                        dc.DrawEllipse(_blob, null, new Point(p.X, p.Y), r, r);
                        dc.Pop();
                        break;
                    }

                    case ParticleKind.Fog:
                    {
                        double r = p.Size * sz;
                        dc.PushOpacity(a);
                        dc.DrawEllipse(_blob, null, new Point(p.X, p.Y), r * 1.8, r * 0.7);
                        dc.Pop();
                        break;
                    }

                    default:
                        dc.DrawEllipse(_dots[lv], null, new Point(p.X, p.Y), p.Size * sz, p.Size * sz);
                        break;
                }
            }
        }

        private static double Hash(int n)
        {
            double s = Math.Sin(n * 12.9898) * 43758.5453;
            return s - Math.Floor(s);   // 0..1 determinista
        }

        /// <summary>
        /// Cortinas de aurora: un cuerpo suave (polígono ondulado con degradado vertical) más pocos rayos anchos
        /// con bordes difusos (3 capas superpuestas) que cambian de brillo despacio. Sin columnas pegadas → sin rayas ni costuras.
        /// </summary>
        private void RenderAurora(DrawingContext dc, ReadOnlySpan<Particle> items, double brightness)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 8 || h < 8) return;

            double segStep = Math.Max(10, w / 48);
            int rays = (int)Math.Clamp(w / 48, 6, 36);
            double slot = w / rays;

            for (int i = 0; i < items.Length; i++)
            {
                ref readonly Particle p = ref items[i];
                double layerAlpha = p.Alpha * brightness * (0.85 + 0.15 * Math.Sin(p.Phase * 0.7));
                if (layerAlpha < 0.02) continue;

                double H = p.Size * _sizeScale, A = p.VY * _sizeScale, baseY = p.Y;
                Brush fill = _layerColors.Length > 0
                    ? _curtains[i % _curtains.Length]
                    : (p.Life < 0.5 ? _auroraA : _auroraB);

                // 1) Cuerpo suave
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    bool first = true;
                    for (double x = -segStep; x <= w + segStep; x += segStep)
                    {
                        double top = baseY
                                     - H * (0.50 + 0.18 * Math.Sin(x * 0.010 + p.Phase))
                                     + A * Math.Sin(x * 0.017 + p.Phase * 1.7)
                                     + 0.5 * A * Math.Sin(x * 0.041 - p.Phase * 0.9);
                        var pt = new Point(x, top);
                        if (first) { ctx.BeginFigure(pt, true, true); first = false; }
                        else ctx.LineTo(pt, true, true);
                    }
                    for (double x = w + segStep; x >= -segStep; x -= segStep)
                        ctx.LineTo(new Point(x, baseY + H * 0.12 + 0.6 * A * Math.Sin(x * 0.013 + p.Phase * 1.2)), true, true);
                }
                geo.Freeze();
                dc.PushOpacity(Math.Clamp(layerAlpha * 0.55, 0, 1));
                dc.DrawGeometry(fill, null, geo);
                dc.Pop();

                // 2) Rayos anchos y difusos
                for (int k = 0; k < rays; k++)
                {
                    double seed = Hash(k + i * 101);
                    double shimmer = 0.5 + 0.5 * Math.Sin(p.Phase * 1.1 + k * 2.3 + i * 1.7);
                    double I = 0.30 + 0.70 * shimmer * (0.5 + 0.5 * seed);
                    double cx = (k + 0.5) * slot + (seed - 0.5) * slot * 0.9 + Math.Sin(p.Phase * 0.5 + k * 1.7) * 6;
                    double rw = slot * (0.9 + 0.5 * Hash(k * 7 + i));
                    double sway = A * Math.Sin(cx * 0.017 + p.Phase * 1.7);
                    double bottom = baseY + H * 0.10 + 0.6 * sway;
                    double top = baseY - H * (0.40 + 0.60 * I) + sway;
                    double hh = bottom - top;
                    if (hh < 2) continue;

                    Brush rayBrush = _layerColors.Length > 0
                        ? _rays[i % _rays.Length]
                        : (p.Life < 0.5 ? _rays[0] : _rays[1]);
                    // El rectángulo se extiende por encima y por debajo de la cortina: el degradado radial lo apaga antes de llegar al borde.
                    double padTop = hh * 0.25, padBottom = hh * 0.45;
                    dc.PushOpacity(Math.Clamp(layerAlpha * 0.60 * I, 0, 1));
                    dc.DrawRectangle(rayBrush, null, new Rect(cx - rw * 0.7, top - padTop, rw * 1.4, hh + padTop + padBottom));
                    dc.Pop();
                }
            }
        }
    }
}
