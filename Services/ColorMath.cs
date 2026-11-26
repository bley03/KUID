using System;
using System.Globalization;
using System.Text;

namespace KUID.Services
{
    /// <summary>Color con canal alfa, sin dependencias de WPF.</summary>
    public readonly record struct Argb(byte A, byte R, byte G, byte B)
    {
        /// <summary>Formato #AARRGGBB en mayúsculas (el que guarda KUID).</summary>
        public string ToHex() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";
    }

    /// <summary>
    /// Matemática de color de los paneles. LÓGICA PURA (se prueba sin interfaz).
    ///
    /// Regla central: el COLOR (RGB) y la OPACIDAD (alfa) son cosas independientes. Elegir una muestra,
    /// un tema o un color en el selector nunca debe mover la opacidad que el usuario fijó; y al cargar
    /// un panel jamás se debe sustituir su alfa por uno fijo.
    /// </summary>
    public static class ColorMath
    {
        /// <summary>
        /// Alfa mínimo del fondo de un panel: con alfa 0 la ventana deja pasar los clics y el DWM puede
        /// colapsar el canal alfa. Es un SUELO (4 %), no un valor impuesto: respeta cualquier opacidad
        /// que el usuario elija por encima.
        /// </summary>
        public const byte MinBackgroundAlpha = 0x0A;

        /// <summary>Borde de fábrica de un panel (el mismo tinte de acento azul de siempre).</summary>
        public const string FactoryBorderColor = "#285B9CF6";

        // ── Texto ↔ color ─────────────────────────────────────────────────────
        /// <summary>Acepta #AARRGGBB, #RRGGBB, #ARGB y #RGB (con o sin #, con espacios alrededor).</summary>
        public static bool TryParseHex(string? text, out Argb color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string s = text.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);

            foreach (char ch in s)
                if (!Uri.IsHexDigit(ch)) return false;

            switch (s.Length)
            {
                case 3: s = "FF" + Duplicate(s); break;   // RGB  -> FFRRGGBB
                case 4: s = Duplicate(s); break;          // ARGB -> AARRGGBB
                case 6: s = "FF" + s; break;              // RRGGBB
                case 8: break;                            // AARRGGBB
                default: return false;
            }

            color = new Argb(Byte(s, 0), Byte(s, 2), Byte(s, 4), Byte(s, 6));
            return true;
        }

        private static string Duplicate(string s)
        {
            var sb = new StringBuilder(s.Length * 2);
            foreach (char c in s) sb.Append(c).Append(c);
            return sb.ToString();
        }

        private static byte Byte(string s, int index)
            => byte.Parse(s.Substring(index, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        // ── Opacidad independiente del color ──────────────────────────────────
        /// <summary>0..1 → 0..255 redondeando (10 % = 0x1A). NaN se trata como opaco.</summary>
        public static byte ToAlpha(double opacity)
        {
            if (double.IsNaN(opacity)) return 255;
            double clamped = Math.Min(1.0, Math.Max(0.0, opacity));
            return (byte)Math.Round(clamped * 255.0, MidpointRounding.AwayFromZero);
        }

        /// <summary>El mismo color con otra opacidad. Si el texto no es un color hexadecimal, se devuelve tal cual.</summary>
        public static string WithOpacity(string hex, double opacity)
            => TryParseHex(hex, out var c) ? (c with { A = ToAlpha(opacity) }).ToHex() : hex;

        /// <summary>Opacidad (0..1) de un color hexadecimal; <paramref name="fallback"/> si no se puede leer.</summary>
        public static double OpacityOf(string? hex, double fallback = 1.0)
            => TryParseHex(hex, out var c) ? c.A / 255.0 : fallback;

        public static byte FloorBackgroundAlpha(byte alpha)
            => alpha < MinBackgroundAlpha ? MinBackgroundAlpha : alpha;

        /// <summary>true si el borde es el de fábrica (el único que debe seguir al color de acento de Windows).</summary>
        public static bool IsFactoryBorder(string? hex)
            => TryParseHex(hex, out var c) && TryParseHex(FactoryBorderColor, out var factory) && c == factory;

        // ── HSV ↔ RGB (selector de color) ─────────────────────────────────────
        public static void HsvToRgb(double h, double s, double v, out byte r, out byte g, out byte b)
        {
            h = ((h % 360) + 360) % 360;
            int i = (int)(h / 60) % 6;
            double f = h / 60 - Math.Floor(h / 60);
            double p = v * (1 - s);
            double q = v * (1 - f * s);
            double t = v * (1 - (1 - f) * s);

            (double dr, double dg, double db) = i switch
            {
                0 => (v, t, p),
                1 => (q, v, p),
                2 => (p, v, t),
                3 => (p, q, v),
                4 => (t, p, v),
                _ => (v, p, q)
            };

            r = (byte)Math.Round(dr * 255);
            g = (byte)Math.Round(dg * 255);
            b = (byte)Math.Round(db * 255);
        }

        public static void RgbToHsv(byte ri, byte gi, byte bi, out double h, out double s, out double v)
        {
            double r = ri / 255.0, g = gi / 255.0, b = bi / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;

            v = max;
            s = max == 0 ? 0 : delta / max;

            if (delta == 0) { h = 0; return; }
            if (max == r) h = 60 * (((g - b) / delta) % 6);
            else if (max == g) h = 60 * ((b - r) / delta + 2);
            else h = 60 * ((r - g) / delta + 4);
            if (h < 0) h += 360;
        }
    }
}
