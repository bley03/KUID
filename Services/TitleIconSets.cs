using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using WPath = System.Windows.Shapes.Path;

namespace KUID.Services
{
    /// <summary>Qué botón de la barra de título se dibuja.</summary>
    public enum TitleIconRole { Folder, Lock, Pin, Collapse, Settings, Delete }

    /// <summary>
    /// Estilos de iconos de la barra de título del panel (candado, pin, minimizar, ajustes, papelera).
    /// Fluent = glifos de Segoe (el aspecto de siempre). Línea / Sólido / Duotono / Neón = vectores propios
    /// de 24×24 que se escalan sin pixelarse. Emoji = emojis a color de Windows.
    /// </summary>
    public static class TitleIconSets
    {
        public const string Fluent  = "Fluent";
        public const string Line    = "Line";
        public const string Solid   = "Solid";
        public const string Duotone = "Duotone";
        public const string Neon    = "Neon";
        public const string Emoji   = "Emoji";

        public static readonly IReadOnlyList<string> All = new[] { Fluent, Line, Solid, Duotone, Neon, Emoji };

        public static string Norm(string? v) => v?.Trim().ToLowerInvariant() switch
        {
            "line"    => Line,
            "solid"   => Solid,
            "duotone" => Duotone,
            "neon"    => Neon,
            "emoji"   => Emoji,
            _         => Fluent
        };

        private const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";
        private const double GlyphSize = 12;
        private const double VectorSize = 14;

        // ── Geometrías de línea (viewBox 24×24) ───────────────────────────────────────────
        private const string LockBody      = "M6 11 H18 V20 H6 Z";
        private const string LockShackleC  = "M8.5 11 V8 A3.5 3.5 0 0 1 15.5 8 V11";
        private const string LockShackleO  = "M8.5 11 V8 A3.5 3.5 0 0 1 15.2 6.4";
        private const string PinLine       = "M9 4 H15 M10 4 V10 L7 14 H17 L14 10 V4 M12 14 V20";
        private const string PinBody       = "M9 4 H15 L14 10 L17 14 H7 L10 10 Z";
        private const string PinNeedle     = "M12 14 V20";
        private const string Minus         = "M6 12 H18";
        private const string Plus          = "M12 6 V18 M6 12 H18";
        private const string GearRing      = "M5.7 12 A6.3 6.3 0 1 1 18.3 12 A6.3 6.3 0 1 1 5.7 12 Z M15 12 A3 3 0 1 0 9 12 A3 3 0 1 0 15 12 Z";
        private const string GearTeeth     = "M12 5.7 L12 2.7 M16.45 7.55 L18.58 5.42 M18.3 12 L21.3 12 M16.45 16.45 L18.58 18.58 M12 18.3 L12 21.3 M7.55 16.45 L5.42 18.58 M5.7 12 L2.7 12 M7.55 7.55 L5.42 5.42";
        private const string TrashLine     = "M4 7 H20 M10 7 V4 H14 V7 M6 7 L7 21 H17 L18 7 M10 11 V17 M14 11 V17";
        private const string TrashBody     = "M6 7 L7 21 H17 L18 7 Z";
        private const string TrashLid      = "M4 7 H20 M10 7 V4 H14 V7";
        private const string TrashRibs     = "M10 11 V17 M14 11 V17";
        private const string FolderLine    = "M3 6 H10 L12 8 H21 V19 H3 Z";

        // ── Geometrías rellenas ──────────────────────────────────────────────────────────
        private const string GearSolid = "M10.03 4.66 L10.3 2.35 L13.7 2.35 L13.97 4.66 L15.8 5.42 L17.62 3.97 L20.03 6.38 L18.58 8.2 L19.34 10.03 L21.65 10.3 L21.65 13.7 L19.34 13.97 L18.58 15.8 L20.03 17.62 L17.62 20.03 L15.8 18.58 L13.97 19.34 L13.7 21.65 L10.3 21.65 L10.03 19.34 L8.2 18.58 L6.38 20.03 L3.97 17.62 L5.42 15.8 L4.66 13.97 L2.35 13.7 L2.35 10.3 L4.66 10.03 L5.42 8.2 L3.97 6.38 L6.38 3.97 L8.2 5.42 Z M15 12 A3 3 0 1 0 9 12 A3 3 0 1 0 15 12 Z";
        private const string FolderSolid = "M3 6 H10 L12 8 H21 V19 H3 Z";

        private static readonly Dictionary<string, Geometry> _geo = new();

        private static Geometry G(string data, bool evenOdd = false)
        {
            string key = (evenOdd ? "E|" : "N|") + data;
            lock (_geo)
            {
                if (_geo.TryGetValue(key, out var g)) return g;
                g = Geometry.Parse((evenOdd ? "F0 " : "F1 ") + data);
                g.Freeze();
                _geo[key] = g;
                return g;
            }
        }

        /// <summary>Color base de cada botón (el mismo que tenían los glifos originales).</summary>
        public static Color BaseColor(TitleIconRole role) => role switch
        {
            TitleIconRole.Delete => Color.FromArgb(0xCC, 0xFF, 0x6B, 0x6B),
            TitleIconRole.Folder => Color.FromRgb(0x88, 0xCC, 0xFF),
            _                    => Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)
        };

        /// <summary>
        /// Construye el icono de un botón. <paramref name="on"/>: candado cerrado, pin anclado o panel colapsado.
        /// </summary>
        public static UIElement Build(TitleIconRole role, string? style, bool on = false)
        {
            style = Norm(style);
            var color = BaseColor(role);

            if (style == Fluent) return FluentGlyph(role, on, color);
            if (style == Emoji)  return EmojiGlyph(role, on);
            return Vector(role, style, on, color);
        }

        // ── Fluent (glifos de Segoe) ────────────────────────────────────────────────────
        private static UIElement FluentGlyph(TitleIconRole role, bool on, Color c)
        {
            string glyph = role switch
            {
                TitleIconRole.Folder   => "\uE8B7",
                TitleIconRole.Lock     => on ? "\uE72E" : "\uE785",
                TitleIconRole.Pin      => "\uE718",
                TitleIconRole.Collapse => on ? "\uE710" : "\uE738",
                TitleIconRole.Settings => "\uE713",
                _                      => "\uE74D"
            };
            return new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily(IconFont),
                FontSize = GlyphSize,
                Foreground = new SolidColorBrush(c),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = role == TitleIconRole.Pin && !on ? 0.75 : 1.0
            };
        }

        // ── Emoji ───────────────────────────────────────────────────────────────────────
        private static UIElement EmojiGlyph(TitleIconRole role, bool on)
        {
            string e = role switch
            {
                TitleIconRole.Folder   => "\U0001F4C2",
                TitleIconRole.Lock     => on ? "\U0001F512" : "\U0001F513",
                TitleIconRole.Pin      => on ? "\U0001F4CD" : "\U0001F4CC",
                TitleIconRole.Collapse => on ? "\u2795" : "\u2796",
                TitleIconRole.Settings => "\u2699",
                _                      => "\U0001F5D1"
            };
            return new TextBlock
            {
                Text = e,
                FontFamily = new FontFamily("Segoe UI Emoji"),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.9
            };
        }

        // ── Vectores (Línea / Sólido / Duotono / Neón) ──────────────────────────────────
        private static UIElement Vector(TitleIconRole role, string style, bool on, Color c)
        {
            var stroke = new SolidColorBrush(c);
            var tint   = new SolidColorBrush(Color.FromArgb((byte)(c.A * 0.28), c.R, c.G, c.B));
            var canvas = new Canvas { Width = 24, Height = 24 };

            void Outline(string d, double thickness = 1.8) => canvas.Children.Add(new WPath
            {
                Data = G(d), Stroke = stroke, StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            });
            void Filled(string d, Brush fill, bool evenOdd = false) =>
                canvas.Children.Add(new WPath { Data = G(d, evenOdd), Fill = fill });
            void Both(string d, Brush fill, double thickness) => canvas.Children.Add(new WPath
            {
                Data = G(d), Fill = fill, Stroke = stroke, StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            });

            bool line = style == Line || style == Neon;
            bool duo  = style == Duotone;
            double t  = duo ? 2.0 : 1.8;

            switch (role)
            {
                case TitleIconRole.Lock:
                    if (line)       { Outline(LockBody); Outline(on ? LockShackleC : LockShackleO); }
                    else if (duo)   { Both(LockBody, tint, t); Outline(on ? LockShackleC : LockShackleO, t); }
                    else            { Filled(LockBody, stroke); Outline(on ? LockShackleC : LockShackleO, 2.2); }
                    break;

                case TitleIconRole.Pin:
                    if (line)       { Outline(PinLine); }
                    else if (duo)   { Both(PinBody, on ? stroke : tint, t); Outline(PinNeedle, t); }
                    else            { Both(PinBody, on ? stroke : Brushes.Transparent, 1.8); Outline(PinNeedle, 2.0); }
                    break;

                case TitleIconRole.Collapse:
                    Outline(on ? Plus : Minus, style == Solid ? 2.6 : t);
                    break;

                case TitleIconRole.Settings:
                    if (line)       { Outline(GearRing); Outline(GearTeeth); }
                    else if (duo)   { Both(GearRing, tint, t); Outline(GearTeeth, t); }
                    else            { Filled(GearSolid, stroke, evenOdd: true); }
                    break;

                case TitleIconRole.Delete:
                    if (line)       { Outline(TrashLine); }
                    else if (duo)   { Both(TrashBody, tint, t); Outline(TrashLid, t); Outline(TrashRibs, t); }
                    else            { Filled(TrashBody, stroke); Outline(TrashLid, 2.2); }
                    break;

                default: // Folder
                    if (line)       { Outline(FolderLine); }
                    else if (duo)   { Both(FolderLine, tint, t); }
                    else            { Filled(FolderSolid, stroke); }
                    break;
            }

            var box = new Viewbox
            {
                Width = VectorSize, Height = VectorSize, Child = canvas,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (style == Neon)
            {
                box.Effect = new DropShadowEffect { Color = role == TitleIconRole.Delete ? Color.FromRgb(0xFF, 0x6B, 0x6B) : Color.FromRgb(0x5B, 0xC8, 0xFF),
                                                    BlurRadius = 7, ShadowDepth = 0, Opacity = 0.9 };
            }
            return box;
        }
    }
}
