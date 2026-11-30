using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace KUID.Views
{
    /// <summary>Estilos de marco dibujados por código.</summary>
    public enum FrameKind { None, Hud, Neon, Red, Violet, Minimal, Glass }

    public static class FrameKinds
    {
        public static readonly string[] All = { "None", "Hud", "Neon", "Red", "Violet", "Minimal", "Glass" };

        public static FrameKind Parse(string? v) => v?.Trim().ToLowerInvariant() switch
        {
            "hud"     => FrameKind.Hud,
            "neon"    => FrameKind.Neon,
            "red"     => FrameKind.Red,
            "violet"  => FrameKind.Violet,
            "minimal" => FrameKind.Minimal,
            "glass"   => FrameKind.Glass,
            _         => FrameKind.None
        };

        /// <summary>Normaliza el texto guardado; "" se conserva (= usar el estilo global).</summary>
        public static string Norm(string? v) =>
            string.IsNullOrWhiteSpace(v) ? "" : All[(int)Parse(v)];

        /// <summary>Color propio de cada estilo (el HUD toma el del borde del panel).</summary>
        public static Color Palette(FrameKind k) => k switch
        {
            FrameKind.Neon    => Color.FromRgb(0x00, 0xE5, 0xFF),
            FrameKind.Red     => Color.FromRgb(0xFF, 0x2D, 0x3D),
            FrameKind.Violet  => Color.FromRgb(0xA8, 0x55, 0xF7),
            FrameKind.Minimal => Color.FromRgb(0xB8, 0xC0, 0xCC),
            FrameKind.Glass   => Color.FromRgb(0x8A, 0xB4, 0xFF),
            _                 => Color.FromRgb(0x4F, 0xD8, 0xFF)
        };

        /// <summary>Espacio que el marco reserva a la izquierda de la barra de título para la «K».</summary>
        public const double LeftReserve = 30;
    }

    /// <summary>Marco decorativo dibujado por código; se redibuja al tamaño exacto del panel.</summary>
    internal sealed class HudFrame : FrameworkElement
    {
        public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
            nameof(Accent), typeof(Color), typeof(HudFrame),
            new FrameworkPropertyMetadata(Color.FromRgb(0x4F, 0xD8, 0xFF), FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
            nameof(Kind), typeof(FrameKind), typeof(HudFrame),
            new FrameworkPropertyMetadata(FrameKind.Hud, FrameworkPropertyMetadataOptions.AffectsRender));

        public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
        public FrameKind Kind { get => (FrameKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

        public HudFrame() { IsHitTestVisible = false; SnapsToDevicePixels = false; }

        // Corte de cada esquina: arriba-izq., arriba-der., abajo-der., abajo-izq.
        private static (double tl, double tr, double br, double bl) Cuts(FrameKind kind, double w, double h)
        {
            double m = Math.Max(0, Math.Min(Math.Min(w, h) / 3.0, 16));
            return kind switch
            {
                FrameKind.Neon    => (m * 0.6, m, m * 0.6, m * 0.6),
                FrameKind.Red     => (m * 0.7, m * 0.7, m * 0.7, m * 0.7),
                FrameKind.Violet  => (m * 0.6, m * 0.6, m * 1.1, m * 0.6),
                FrameKind.Minimal => (m * 0.5, m * 0.5, m * 0.5, m * 0.5),
                _                 => (m, m * 0.55, m, m * 0.55)
            };
        }

        /// <summary>Contorno del estilo, desplazado hacia dentro <paramref name="inset"/> px.</summary>
        public static Geometry Outline(FrameKind kind, double w, double h, double inset = 0)
        {
            if (kind == FrameKind.Glass)
            {
                double r = Math.Max(2, 11 - inset);
                var rg = new RectangleGeometry(new Rect(inset, inset, Math.Max(1, w - 2 * inset), Math.Max(1, h - 2 * inset)), r, r);
                rg.Freeze();
                return rg;
            }

            var (tl, tr, br, bl) = Cuts(kind, w, h);
            double i = inset, k = inset * 0.41;
            double ctl = Math.Max(0, tl - k), ctr = Math.Max(0, tr - k), cbr = Math.Max(0, br - k), cbl = Math.Max(0, bl - k);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(i + ctl, i), true, true);
                c.LineTo(new Point(w - i - ctr, i), true, false);
                c.LineTo(new Point(w - i, i + ctr), true, false);
                c.LineTo(new Point(w - i, h - i - cbr), true, false);
                c.LineTo(new Point(w - i - cbr, h - i), true, false);
                c.LineTo(new Point(i + cbl, h - i), true, false);
                c.LineTo(new Point(i, h - i - cbl), true, false);
                c.LineTo(new Point(i, i + ctl), true, false);
            }
            g.Freeze();
            return g;
        }

        private static Pen MakePen(Color a, byte alpha, double th, Brush? brush = null) =>
            new Pen(brush ?? new SolidColorBrush(Color.FromArgb(alpha, a.R, a.G, a.B)), th)
            { LineJoin = PenLineJoin.Miter, StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 60 || h < 24 || Kind == FrameKind.None) return;

            Color a = Accent;
            Pen P(byte alpha, double th) => MakePen(a, alpha, th);
            var kind = Kind;

            switch (kind)
            {
                case FrameKind.Hud:     DrawHud(dc, w, h, P); break;
                case FrameKind.Neon:    DrawNeon(dc, w, h, a, P); break;
                case FrameKind.Red:     DrawRed(dc, w, h, a, P); break;
                case FrameKind.Violet:  DrawViolet(dc, w, h, a, P); break;
                case FrameKind.Minimal: DrawMinimal(dc, w, h, P); break;
                case FrameKind.Glass:   DrawGlass(dc, w, h); break;
            }

            DrawLogoK(dc, kind, a, h);
        }

        // ── Futurista HUD ──────────────────────────────────────────────────────────────
        private void DrawHud(DrawingContext dc, double w, double h, Func<byte, double, Pen> P)
        {
            var outer = Outline(FrameKind.Hud, w, h, 1.2);
            dc.DrawGeometry(null, P(28, 7), outer);
            dc.DrawGeometry(null, P(60, 3.5), outer);
            dc.DrawGeometry(null, P(235, 1.4), outer);
            dc.DrawGeometry(null, P(95, 1), Outline(FrameKind.Hud, w, h, 5));

            var (tl, _, br, _) = Cuts(FrameKind.Hud, w, h);
            var bright = P(255, 3);
            double len = Math.Min(34, w / 4);
            dc.DrawLine(bright, new Point(tl + 1, 1.2), new Point(tl + len, 1.2));
            dc.DrawLine(bright, new Point(1.2, tl + 1), new Point(1.2, tl + Math.Min(len, h / 2 - tl)));
            dc.DrawLine(bright, new Point(w - br - 1, h - 1.2), new Point(w - br - len, h - 1.2));
            dc.DrawLine(bright, new Point(w - 1.2, h - br - 1), new Point(w - 1.2, h - br - Math.Min(len, h / 2 - br)));

            if (w > 170 && h > 56)
            {
                var stripe = P(210, 2.4);
                for (int n = 0; n < 3; n++)
                {
                    double x = w - 46 + n * 9;
                    dc.DrawLine(stripe, new Point(x, h - 7), new Point(x + 14, h - 21));
                }
            }
            dc.DrawLine(P(170, 2), new Point(w - 34, 1.2), new Point(w - 22, 1.2));
        }

        // ── Neón cian: contorno intenso y trazos tipo circuito ─────────────────────────
        private void DrawNeon(DrawingContext dc, double w, double h, Color a, Func<byte, double, Pen> P)
        {
            var outer = Outline(FrameKind.Neon, w, h, 1.2);
            dc.DrawGeometry(null, P(22, 11), outer);
            dc.DrawGeometry(null, P(55, 5.5), outer);
            dc.DrawGeometry(null, P(255, 1.6), outer);
            dc.DrawGeometry(null, P(80, 1), Outline(FrameKind.Neon, w, h, 5.5));

            if (w > 220)
            {
                var trace = P(230, 1.6);
                // Circuito arriba a la derecha (bajo la barra de botones)
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(w - 150, 4.5), false, false);
                    c.LineTo(new Point(w - 132, 4.5), true, false);
                    c.LineTo(new Point(w - 126, 10), true, false);
                    c.LineTo(new Point(w - 70, 10), true, false);
                }
                g.Freeze();
                dc.DrawGeometry(null, trace, g);
                dc.DrawRectangle(new SolidColorBrush(a), null, new Rect(w - 66, 8.2, 3.6, 3.6));

                // Circuito abajo a la izquierda
                if (h > 50)
                {
                    var g2 = new StreamGeometry();
                    using (var c = g2.Open())
                    {
                        c.BeginFigure(new Point(30, h - 4.5), false, false);
                        c.LineTo(new Point(70, h - 4.5), true, false);
                        c.LineTo(new Point(78, h - 11), true, false);
                        c.LineTo(new Point(130, h - 11), true, false);
                    }
                    g2.Freeze();
                    dc.DrawGeometry(null, trace, g2);
                    dc.DrawRectangle(new SolidColorBrush(a), null, new Rect(134, h - 12.8, 3.6, 3.6));
                }
            }
        }

        // ── Rojo agresivo: doble borde y tajos inclinados ──────────────────────────────
        private void DrawRed(DrawingContext dc, double w, double h, Color a, Func<byte, double, Pen> P)
        {
            var outer = Outline(FrameKind.Red, w, h, 1.2);
            dc.DrawGeometry(null, P(26, 8), outer);
            dc.DrawGeometry(null, P(70, 4), outer);
            dc.DrawGeometry(null, P(255, 1.8), outer);
            dc.DrawGeometry(null, P(140, 1.2), Outline(FrameKind.Red, w, h, 4.5));

            if (w > 200 && h > 50)
            {
                var slash = new SolidColorBrush(Color.FromArgb(230, a.R, a.G, a.B));
                void Slash(double x, double y, double dx, double dy, double wd)
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(new Point(x, y), true, true);
                        c.LineTo(new Point(x + wd, y), true, false);
                        c.LineTo(new Point(x + wd + dx, y + dy), true, false);
                        c.LineTo(new Point(x + dx, y + dy), true, false);
                    }
                    g.Freeze();
                    dc.DrawGeometry(slash, null, g);
                }
                // tajos abajo a la izquierda y arriba a la derecha
                for (int n = 0; n < 3; n++) Slash(10 + n * 11, h - 3.5, 12, -9, 5);
                for (int n = 0; n < 2; n++) Slash(w - 72 + n * 11, 3.5, 12, 9, 5);
            }
        }

        // ── Violeta: bordes finos y triángulo relleno abajo a la derecha ───────────────
        private void DrawViolet(DrawingContext dc, double w, double h, Color a, Func<byte, double, Pen> P)
        {
            var outer = Outline(FrameKind.Violet, w, h, 1.2);
            dc.DrawGeometry(null, P(24, 8), outer);
            dc.DrawGeometry(null, P(58, 4), outer);
            dc.DrawGeometry(null, P(240, 1.5), outer);
            dc.DrawGeometry(null, P(90, 1), Outline(FrameKind.Violet, w, h, 5));

            var (_, _, br, _) = Cuts(FrameKind.Violet, w, h);
            double s = Math.Min(30, h / 2.2);
            var tri = new StreamGeometry();
            using (var c = tri.Open())
            {
                c.BeginFigure(new Point(w - 1.2, h - br - s), true, true);
                c.LineTo(new Point(w - 1.2, h - br - 1), true, false);
                c.LineTo(new Point(w - br - 1, h - 1.2), true, false);
                c.LineTo(new Point(w - br - s, h - 1.2), true, false);
            }
            tri.Freeze();
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(220, a.R, a.G, a.B)), null, tri);

            if (w > 200)
            {
                var th = P(200, 1.6);
                for (int n = 0; n < 3; n++)
                    dc.DrawLine(th, new Point(w - 74 + n * 8, 4), new Point(w - 62 + n * 8, 10));
            }
        }

        // ── Minimalista: una línea fina y marcas discretas ─────────────────────────────
        private void DrawMinimal(DrawingContext dc, double w, double h, Func<byte, double, Pen> P)
        {
            var outer = Outline(FrameKind.Minimal, w, h, 1);
            dc.DrawGeometry(null, P(36, 4), outer);
            dc.DrawGeometry(null, P(215, 1.2), outer);
            var tick = P(255, 2);
            double l = Math.Min(18, w / 6);
            dc.DrawLine(tick, new Point(8, 1), new Point(8 + l, 1));
            dc.DrawLine(tick, new Point(w - 8, h - 1), new Point(w - 8 - l, h - 1));
        }

        // ── Cristal: reflejo translúcido y borde en degradado ──────────────────────────
        private void DrawGlass(DrawingContext dc, double w, double h)
        {
            var shape = Outline(FrameKind.Glass, w, h, 1.2);
            var grad = new LinearGradientBrush(Color.FromRgb(0x8A, 0xB4, 0xFF), Color.FromRgb(0xC0, 0x84, 0xFC), 20);
            grad.Freeze();

            // Brillo suave en la mitad superior
            var sheen = new LinearGradientBrush(
                new GradientStopCollection {
                    new GradientStop(Color.FromArgb(70, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) },
                new Point(0, 0), new Point(0, 1));
            sheen.Freeze();
            double sh = Math.Min(h * 0.5, 40);
            dc.PushClip(Outline(FrameKind.Glass, w, h, 1.2));
            dc.DrawRectangle(sheen, null, new Rect(0, 0, w, sh));
            // Destello diagonal
            var glare = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                double gx = w * 0.18;
                c.BeginFigure(new Point(gx, 0), true, true);
                c.LineTo(new Point(gx + 26, 0), true, false);
                c.LineTo(new Point(gx + 6, sh), true, false);
                c.LineTo(new Point(gx - 20, sh), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(glare, null, g);
            dc.Pop();

            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(50, 0x8A, 0xB4, 0xFF)), 7), shape);
            dc.DrawGeometry(null, new Pen(grad, 2.2), shape);
        }

        // ── «K» de KUID en la esquina de la barra de título ────────────────────────────
        private void DrawLogoK(DrawingContext dc, FrameKind kind, Color a, double h)
        {
            var tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Italic, FontWeights.Black, FontStretches.Normal);
            var ft = new FormattedText("K", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 20,
                new SolidColorBrush(Color.FromArgb(kind == FrameKind.Minimal ? (byte)200 : (byte)255, a.R, a.G, a.B)),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            const double barH = 34;
            double x = 12, y = (barH - ft.Height) / 2;
            if (kind != FrameKind.Minimal)
            {
                // resplandor suave detrás de la letra
                var glow = ft.BuildGeometry(new Point(x, y));
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(60, a.R, a.G, a.B)), 4) { LineJoin = PenLineJoin.Round }, glow);
            }
            dc.DrawText(ft, new Point(x, y));
        }
    }
}
