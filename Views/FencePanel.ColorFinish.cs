using KUID.Services;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KUID.Views
{
    // Acabados de color opcionales (resplandor neón, brillo perlado) y borde animado.
    // Son capas vectoriales DENTRO del panel: no usan DropShadowEffect (caro en ventanas con transparencia)
    // ni partículas. La animación solo mueve opacidad, gira un degradado o recorre tonos de color.
    public partial class FencePanel
    {
        private bool _finishSizeHooked;
        private string _glowKey = string.Empty;

        /// <summary>Color del halo: el del marco HUD si lo hay (es el que se ve); si no, el del borde.</summary>
        private Color FinishColor()
        {
            Color c;
            if (_hudFrame != null && _hudFrame.Visibility == Visibility.Visible) c = _hudFrame.Accent;
            else c = MainBorder.BorderBrush is SolidColorBrush b ? b.Color : _accentColor;

            double luma = 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
            if (luma < 70) c = _accentColor;   // un borde casi negro no daría halo visible
            c.A = 0xFF;
            return c;
        }

        public void ApplyColorFinish()
        {
            try
            {
                if (FinishLayer == null) return;
                var s = FenceManager.Instance.Settings;
                bool glow = s.ColorNeonGlow, pearl = s.ColorPearlSheen;

                if (!glow && !pearl)
                {
                    FinishLayer.Visibility = Visibility.Collapsed;
                    PearlSheen.Visibility = Visibility.Collapsed;
                    SetGlowVisible(false);
                    _glowKey = string.Empty;
                    RefreshFinishAnimation();
                    return;
                }

                if (!_finishSizeHooked)
                {
                    _finishSizeHooked = true;
                    // Un panel enrollado (solo barra de título) necesita un halo más fino: se reajusta al cambiar de tamaño.
                    MainBorder.SizeChanged += (_, _) => { if (FinishLayer.Visibility == Visibility.Visible) ApplyColorFinish(); };
                }

                double k = Math.Clamp(s.ColorFinishStrength, 0, 100) / 100.0;
                double bw = FenceLook.ClampBorder(PanelBorderWidth);
                double r = Math.Max(0, FenceLook.ClampRadius(PanelCornerRadius) - bw);
                FinishLayer.Visibility = Visibility.Visible;
                SweepCore.CornerRadius = SweepHalo.CornerRadius = new CornerRadius(r);

                // ── Perlado: reflejo nacarado + borde iridiscente ──
                PearlSheen.Visibility = pearl ? Visibility.Visible : Visibility.Collapsed;
                if (pearl)
                {
                    PearlSheen.Opacity = 0.35 + 0.65 * k;
                    PearlSheen.CornerRadius = new CornerRadius(r);
                }

                // ── Neón: halo que se desvanece hacia dentro + núcleo brillante tipo tubo ──
                SetGlowVisible(glow);
                if (glow)
                {
                    Color c = FinishColor();
                    double w = MainBorder.ActualWidth, h = MainBorder.ActualHeight;
                    double minDim = (w > 0 && h > 0) ? Math.Min(w, h) : 120;
                    double depth = Math.Max(4, Math.Min(12 + 30 * k, minDim / 3.0));   // hondura del halo (px)
                    double a = 0.22 + 0.58 * k;                                        // alfa en el borde

                    GlowTop.Height = depth; GlowBottom.Height = depth;
                    GlowLeft.Width = depth; GlowRight.Width = depth;

                    // Los pinceles solo se rehacen si cambió algo que los afecte: así una animación de color en curso
                    // no se pierde cada vez que el panel cambia de tamaño.
                    string gk = $"{c}|{k:0.000}|{r:0.0}";
                    if (gk != _glowKey)
                    {
                        _glowKey = gk;
                        ClearHueAnimation();
                        _finishAnimKey = string.Empty;   // Refresh reengancha la animación a los pinceles nuevos

                        GlowTop.Background    = Fade(c, a, new Point(0.5, 0), new Point(0.5, 1));
                        GlowBottom.Background = Fade(c, a, new Point(0.5, 1), new Point(0.5, 0));
                        GlowLeft.Background   = Fade(c, a, new Point(0, 0.5), new Point(1, 0.5));
                        GlowRight.Background  = Fade(c, a, new Point(1, 0.5), new Point(0, 0.5));

                        // Núcleo: línea fina aclarada hacia blanco (como el centro de un tubo de neón) + un trazo medio.
                        SetEdge(GlowEdge1, Mix(c, Colors.White, 0.45), 0.45 + 0.55 * k, 1.0, 0.0, r);
                        SetEdge(GlowEdge2, c, 0.18 + 0.50 * k, 2.0, 1.0, r);
                    }
                }

                RefreshFinishAnimation();
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo aplicar el acabado de color del panel.", ex);
            }
        }

        // ── Borde animado ─────────────────────────────────────────────────────
        // Siete estilos sobre el resplandor neón, sin Effect ni partículas:
        //  • Respiración / Latido / Parpadeo: animan la opacidad del halo (continua, doble pulso, o a saltos).
        //  • Luz que recorre: gira un degradado sobre el marco (dos destellos opuestos con cola difusa).
        //  • Órbita suave: los cuatro lados respiran con un cuarto de desfase y la luz parece girar.
        //  • Arcoíris / Aurora: recorren tonos del color del halo (completo, o ±45° suave).
        // Tope de 30 fps. Se pausan solas con FxThrottle (modo Gaming/Ahorro, ventana a pantalla completa
        // encima del monitor, usuario ausente) y con el panel oculto.
        private string _finishAnimKey = string.Empty;
        private bool _finishThrottleHooked, _finishClosedHooked;
        private RotateTransform? _sweepRotate;
        private readonly List<(Animatable Target, DependencyProperty Prop)> _hueTargets = new();

        private void RefreshFinishAnimation()
        {
            if (FinishLayer == null) return;
            var s = FenceManager.Instance.Settings;
            string style = ColorFinishAnim.Norm(s.ColorAnimStyle);
            bool configured = s.ColorNeonGlow && style != ColorFinishAnim.Off;

            if (configured) HookFinishThrottle(); else UnhookFinishThrottle();

            bool want = configured && IsVisible && !FxThrottle.IdlePaused && !FxThrottle.IsCovered(this);
            double speed = ColorFinishAnim.ClampSpeed(s.ColorAnimSpeed);
            bool colorBound = style == ColorFinishAnim.Sweep || ColorFinishAnim.IsHue(style);   // estos dependen del color
            string key = !want ? string.Empty
                : colorBound ? $"{style}|{speed:0.00}|{FinishColor()}"
                : $"{style}|{speed:0.00}";
            if (key == _finishAnimKey) return;   // ya corre exactamente así

            StopFinishAnimation();
            if (!want) return;

            switch (style)
            {
                case ColorFinishAnim.Breath:    StartBreath(speed); break;
                case ColorFinishAnim.Heartbeat: StartHeartbeat(speed); break;
                case ColorFinishAnim.Sweep:     StartSweep(speed); break;
                case ColorFinishAnim.Orbit:     StartOrbit(speed); break;
                case ColorFinishAnim.Flicker:   StartFlicker(speed); break;
                case ColorFinishAnim.Rainbow:   StartHue(speed, full: true); break;
                case ColorFinishAnim.Aurora:    StartHue(speed, full: false); break;
            }
            _finishAnimKey = key;
        }

        private void StopFinishAnimation()
        {
            _finishAnimKey = string.Empty;
            GlowHost.BeginAnimation(UIElement.OpacityProperty, null);
            GlowHost.Opacity = 1.0;
            foreach (var band in new[] { GlowTop, GlowRight, GlowBottom, GlowLeft })
            {
                band.BeginAnimation(UIElement.OpacityProperty, null);
                band.Opacity = 1.0;
            }
            ClearHueAnimation();
            _sweepRotate?.BeginAnimation(RotateTransform.AngleProperty, null);
            _sweepRotate = null;
            SweepCore.BorderBrush = null;
            SweepHalo.BorderBrush = null;
            SweepHost.Visibility = Visibility.Collapsed;
        }

        private void ClearHueAnimation()
        {
            foreach (var (target, prop) in _hueTargets) target.BeginAnimation(prop, null);
            _hueTargets.Clear();
        }

        private static IEasingFunction Sine() => new SineEase { EasingMode = EasingMode.EaseInOut };

        private void StartBreath(double speed)
        {
            var a = new DoubleAnimation(1.0, 0.30, TimeSpan.FromSeconds(2.4 / speed))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = Sine(),
            };
            Timeline.SetDesiredFrameRate(a, 30);
            GlowHost.BeginAnimation(UIElement.OpacityProperty, a);
        }

        private void StartHeartbeat(double speed)
        {
            var f = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(1.6 / speed),
                RepeatBehavior = RepeatBehavior.Forever,
            };
            void K(double frac, double v) => f.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromPercent(frac)) { EasingFunction = Sine() });
            K(0.00, 0.40);
            K(0.10, 1.00);   // «lub»
            K(0.20, 0.55);
            K(0.30, 0.92);   // «dub»
            K(0.55, 0.40);
            K(1.00, 0.40);   // reposo
            Timeline.SetDesiredFrameRate(f, 30);
            GlowHost.BeginAnimation(UIElement.OpacityProperty, f);
        }

        private void StartFlicker(double speed)
        {
            var f = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(7.0 / speed),
                RepeatBehavior = RepeatBehavior.Forever,
            };
            void K(double t, double v) => f.KeyFrames.Add(new DiscreteDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t / speed))));
            K(0.00, 1.00);
            K(2.20, 0.30); K(2.27, 1.00); K(2.36, 0.55); K(2.44, 1.00);   // primer titileo
            K(5.10, 0.22); K(5.17, 0.95); K(5.26, 0.40); K(5.36, 1.00);   // segundo, algo más fuerte
            Timeline.SetDesiredFrameRate(f, 30);
            GlowHost.BeginAnimation(UIElement.OpacityProperty, f);
        }

        private void StartOrbit(double speed)
        {
            double period = 3.2 / speed;
            var bands = new[] { GlowTop, GlowRight, GlowBottom, GlowLeft };   // en sentido horario
            for (int i = 0; i < bands.Length; i++)
            {
                bands[i].Opacity = 0.12;   // valor base hasta que le toca su turno
                var a = new DoubleAnimation(0.12, 1.0, TimeSpan.FromSeconds(period / 2))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromSeconds(i * period / 4),
                    EasingFunction = Sine(),
                };
                Timeline.SetDesiredFrameRate(a, 30);
                bands[i].BeginAnimation(UIElement.OpacityProperty, a);
            }
        }

        private void StartSweep(double speed)
        {
            Color c = FinishColor();
            Color core = Mix(c, Colors.White, 0.55);
            byte A(double f) => (byte)Math.Clamp((int)Math.Round(255 * f), 0, 255);

            var br = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            br.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0.00));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0.36));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.55), c.R, c.G, c.B), 0.45));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(255, core.R, core.G, core.B), 0.50));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.55), c.R, c.G, c.B), 0.55));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0.64));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1.00));

            _sweepRotate = new RotateTransform(0, 0.5, 0.5);
            br.RelativeTransform = _sweepRotate;
            SweepCore.BorderBrush = br;
            SweepHalo.BorderBrush = br;
            SweepHost.Visibility = Visibility.Visible;

            var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(4.5 / speed)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(spin, 30);
            _sweepRotate.BeginAnimation(RotateTransform.AngleProperty, spin);
        }

        /// <summary>Recorre tonos: Arcoíris da la vuelta completa al círculo cromático; Aurora oscila ±45° alrededor del color base.</summary>
        private void StartHue(double speed, bool full)
        {
            RgbToHsv(FinishColor(), out double h, out double sat, out double val);
            sat = Math.Max(sat, 0.75);   // un neón se ve saturado y luminoso aunque el color base sea apagado
            val = Math.Max(val, 0.95);
            double period = (full ? 10.0 : 8.0) / speed;

            ColorAnimationUsingKeyFrames Make(byte alpha, Func<Color, Color> tint)
            {
                var anim = new ColorAnimationUsingKeyFrames
                {
                    Duration = TimeSpan.FromSeconds(period),
                    RepeatBehavior = RepeatBehavior.Forever,
                };
                void Key(double frac, double hue)
                {
                    Color col = tint(HsvToRgb(hue, sat, val));
                    col.A = alpha;   // cada parada conserva su propia transparencia
                    var kt = KeyTime.FromPercent(frac);
                    anim.KeyFrames.Add(full
                        ? new LinearColorKeyFrame(col, kt)
                        : new EasingColorKeyFrame(col, kt) { EasingFunction = Sine() });
                }
                if (full) { for (int i = 0; i <= 6; i++) Key(i / 6.0, h + 60.0 * i); }
                else { Key(0.00, h); Key(0.25, h + 45); Key(0.50, h); Key(0.75, h - 45); Key(1.00, h); }
                Timeline.SetDesiredFrameRate(anim, 30);
                return anim;
            }

            void Animate(Animatable target, DependencyProperty prop, byte alpha, Func<Color, Color> tint)
            {
                target.BeginAnimation(prop, Make(alpha, tint));
                _hueTargets.Add((target, prop));
            }

            foreach (var band in new[] { GlowTop, GlowBottom, GlowLeft, GlowRight })
                if (band.Background is LinearGradientBrush g)
                    foreach (var stop in g.GradientStops)
                        Animate(stop, GradientStop.ColorProperty, stop.Color.A, x => x);

            if (GlowEdge1.BorderBrush is SolidColorBrush core) Animate(core, SolidColorBrush.ColorProperty, core.Color.A, x => Mix(x, Colors.White, 0.45));
            if (GlowEdge2.BorderBrush is SolidColorBrush mid)  Animate(mid,  SolidColorBrush.ColorProperty, mid.Color.A,  x => x);
        }

        private void HookFinishThrottle()
        {
            if (_finishThrottleHooked) return;
            _finishThrottleHooked = true;
            FxThrottle.Acquire();
            FxThrottle.Changed += RefreshFinishAnimation;
            IsVisibleChanged += OnFinishVisibleChanged;
            if (!_finishClosedHooked) { _finishClosedHooked = true; Closed += (_, _) => UnhookFinishThrottle(); }
        }

        private void UnhookFinishThrottle()
        {
            if (!_finishThrottleHooked) { StopFinishAnimation(); return; }
            _finishThrottleHooked = false;
            FxThrottle.Changed -= RefreshFinishAnimation;
            IsVisibleChanged -= OnFinishVisibleChanged;
            FxThrottle.Release();
            StopFinishAnimation();
        }

        private void OnFinishVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => RefreshFinishAnimation();

        // ── Utilidades ────────────────────────────────────────────────────────
        private void SetGlowVisible(bool on)
        {
            var v = on ? Visibility.Visible : Visibility.Collapsed;
            GlowTop.Visibility = GlowBottom.Visibility = GlowLeft.Visibility = GlowRight.Visibility = v;
            GlowEdge1.Visibility = GlowEdge2.Visibility = v;
        }

        private static Color Mix(Color a, Color b, double t)
            => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

        private static void RgbToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            v = max;
            s = max <= 0 ? 0 : d / max;
            if (d <= 0) h = 0;
            else if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
        }

        private static Color HsvToRgb(double h, double s, double v)
        {
            h %= 360; if (h < 0) h += 360;
            double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c;
            double r, g, b;
            if (h < 60)       { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else              { r = c; g = 0; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }

        /// <summary>Degradado de color a transparente con caída suave (no lineal), para que parezca luz y no una banda.
        /// No se congela: los estilos de color (Arcoíris/Aurora) animan sus paradas.</summary>
        private static LinearGradientBrush Fade(Color c, double alpha, Point from, Point to)
        {
            byte A(double f) => (byte)Math.Clamp((int)Math.Round(255 * alpha * f), 0, 255);
            var g = new LinearGradientBrush { StartPoint = from, EndPoint = to };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A(1.00), c.R, c.G, c.B), 0.00));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.45), c.R, c.G, c.B), 0.30));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.14), c.R, c.G, c.B), 0.65));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1.00));
            return g;
        }

        private static void SetEdge(Border edge, Color c, double alpha, double thickness, double inset, double outerRadius)
        {
            byte a = (byte)Math.Clamp((int)Math.Round(255 * alpha), 0, 255);
            edge.BorderBrush = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            edge.BorderThickness = new Thickness(thickness);
            edge.Margin = new Thickness(inset);
            edge.CornerRadius = new CornerRadius(Math.Max(0, outerRadius - inset));
        }
    }
}
