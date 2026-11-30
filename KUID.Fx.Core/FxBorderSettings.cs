using System;
using System.Collections.Generic;
using System.Globalization;

namespace KUID.Services.Fx
{
    /// <summary>
    /// Efecto de borde de un panel. Es independiente del tema animado: se activa, se quita y se personaliza por separado,
    /// y se dibuja como su propia instancia del motor FX encima del panel.
    /// </summary>
    public sealed class FxBorderSettings
    {
        public const string StyleBreath = "breath", StyleComet = "comet", StyleElectric = "electric",
            StyleLines = "lines", StyleParticles = "particles", StyleGlow = "glow";

        /// <summary>Estilos disponibles, en el orden en que se muestran.</summary>
        public static readonly IReadOnlyList<(string Id, string Name)> Styles = new[]
        {
            (StyleComet,     "☄  Cometa que recorre el marco"),
            (StyleBreath,    "◌  Respiración"),
            (StyleElectric,  "⚡  Eléctrico"),
            (StyleLines,     "╱  Líneas de energía"),
            (StyleParticles, "✦  Partículas"),
            (StyleGlow,      "◉  Resplandor suave"),
        };

        public bool Enabled { get; set; }
        public string Style { get; set; } = StyleComet;
        /// <summary>«» = automático: usa el color del borde del panel, así se adapta al tema.</summary>
        public string Color { get; set; } = string.Empty;
        public double Intensity { get; set; } = 1.0;   // 0.2 – 2.5
        public double Speed { get; set; } = 1.0;       // 0.25 – 3
        public double Width { get; set; } = 1.0;       // 0.5 – 3

        public int Sanitize()
        {
            int repairs = 0;
            string style = (Style ?? string.Empty).Trim().ToLowerInvariant();
            bool known = false;
            foreach (var s in Styles) if (s.Id == style) { known = true; break; }
            if (!known) style = StyleComet;
            if (style != Style) { Style = style; repairs++; }

            string color = FxValueRules.NormalizeColor(Color);
            if (color != Color) { Color = color; repairs++; }

            double intensity = Clamp(Intensity, 0.2, 2.5, 1.0);
            if (intensity != Intensity) { Intensity = intensity; repairs++; }
            double speed = Clamp(Speed, 0.25, 3.0, 1.0);
            if (speed != Speed) { Speed = speed; repairs++; }
            double width = Clamp(Width, 0.5, 3.0, 1.0);
            if (width != Width) { Width = width; repairs++; }
            return repairs;
        }

        public FxBorderSettings Copy() => new()
        {
            Enabled = Enabled, Style = Style ?? StyleComet, Color = Color ?? string.Empty,
            Intensity = Intensity, Speed = Speed, Width = Width
        };

        /// <summary>Clave estable: si no cambia (incluido el color efectivo y el tamaño aproximado) no hace falta recrear el efecto.</summary>
        public string ConfigurationKey(string effectiveColor, int sizeBucket)
        {
            FxBorderSettings clean = Copy();
            clean.Sanitize();
            return string.Join("|", clean.Enabled, clean.Style, effectiveColor,
                clean.Intensity.ToString("0.###", CultureInfo.InvariantCulture),
                clean.Speed.ToString("0.###", CultureInfo.InvariantCulture),
                clean.Width.ToString("0.###", CultureInfo.InvariantCulture), sizeBucket);
        }

        /// <summary>Grupo de tamaño del panel (por perímetro): al cambiar de grupo se reajusta la cantidad de partículas.</summary>
        public static int SizeBucket(double width, double height)
        {
            if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0) return 0;
            return (int)Math.Clamp(Math.Round(2 * (width + height) / 300.0), 1, 24);
        }

        private static double Clamp(double v, double min, double max, double def) =>
            double.IsNaN(v) || double.IsInfinity(v) ? def : Math.Clamp(v, min, max);
    }

    /// <summary>Construye la receta del motor FX para un efecto de borde. LÓGICA PURA (se prueba sin interfaz).</summary>
    public static class FxBorderRecipes
    {
        public const string FallbackColor = "#5B9CF6";

        /// <summary>Color que se usará: el elegido o, en automático, el del borde del panel (con respaldo azul).</summary>
        public static string EffectiveColor(FxBorderSettings settings, string? autoColor)
        {
            string chosen = FxValueRules.NormalizeColor(settings?.Color);
            if (chosen.Length > 0) return chosen;
            string auto = FxValueRules.NormalizeColor(autoColor);
            return auto.Length > 0 ? auto : FallbackColor;
        }

        /// <summary>Aclara un color hacia el blanco (0 = igual, 1 = blanco) para los núcleos brillantes.</summary>
        public static string Lighten(string color, double amount)
        {
            string c = FxValueRules.NormalizeColor(color);
            if (c.Length == 0) c = FallbackColor;
            int r = Convert.ToInt32(c.Substring(1, 2), 16), g = Convert.ToInt32(c.Substring(3, 2), 16), b = Convert.ToInt32(c.Substring(5, 2), 16);
            amount = Math.Clamp(amount, 0, 1);
            r += (int)((255 - r) * amount); g += (int)((255 - g) * amount); b += (int)((255 - b) * amount);
            return "#" + r.ToString("X2") + g.ToString("X2") + b.ToString("X2");
        }

        /// <summary>
        /// Receta del borde. <paramref name="width"/> y <paramref name="height"/> son el tamaño del panel en DIP:
        /// la cantidad de partículas crece con el perímetro para que un panel grande no quede vacío ni uno pequeño saturado.
        /// </summary>
        public static FxRecipe Build(FxBorderSettings settings, string effectiveColor, double width, double height)
        {
            FxBorderSettings s = settings.Copy();
            s.Sanitize();
            string color = FxValueRules.NormalizeColor(effectiveColor);
            if (color.Length == 0) color = FallbackColor;
            string bright = Lighten(color, 0.55);

            double perimeter = double.IsFinite(width) && double.IsFinite(height) && width > 0 && height > 0 ? 2 * (width + height) : 900;
            double scale = Math.Clamp(perimeter / 900.0, 0.5, 2.5);
            double I = s.Intensity, S = s.Speed, W = s.Width;
            double alpha = Math.Clamp(0.4 * I, 0.05, 1.0);

            var r = new FxRecipe
            {
                Id = "border_" + s.Style, Name = "Efecto de borde", Colors = { color, bright },
                Warmup = 1.5, Fps = 30
            };

            switch (s.Style)
            {
                case FxBorderSettings.StyleBreath:
                    r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.Breath, Color = color, Alpha = Math.Clamp(0.5 * I, 0.05, 1), Width = 2.5 * W, Speed = S });
                    r.Layers.Add(new FxLayer
                    {
                        Shape = FxShape.Glow, Region = FxRegion.Edges, SizeMin = 12, SizeMax = 26, AlphaCurve = FxAlphaCurve.Pulse,
                        AlphaMin = 0.05, AlphaMax = Math.Clamp(0.14 * I, 0.05, 0.4), GlowIntensity = 1.4,
                        Rate = 2.5 * scale, Max = (int)Math.Clamp(14 * scale, 6, 40), LifeMin = 3, LifeMax = 5, SpeedMin = 0, SpeedMax = 3, WindResponse = 0
                    });
                    break;

                case FxBorderSettings.StyleElectric:
                    r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.Lightning, Color = bright, Alpha = Math.Clamp(0.75 * I, 0.1, 1), Frequency = 1.4 * S, Amplitude = 24, Segments = 14, Width = 1.6 * W, Speed = S });
                    r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.FrameComet, Color = color, Alpha = Math.Clamp(0.35 * I, 0.05, 1), Width = 1.2 * W, Speed = 1.4 * S });
                    r.Layers.Add(new FxLayer
                    {
                        Shape = FxShape.Lightning, Region = FxRegion.Edges, Colors = { color, "#FFFFFF" }, SizeMin = 8, SizeMax = 18,
                        AlphaMin = 0.5, AlphaMax = Math.Clamp(0.9 * I, 0.3, 1), AlphaCurve = FxAlphaCurve.FadeOut,
                        Rate = 2 * I * scale, Max = (int)Math.Clamp(10 * scale * I, 4, 40), LifeMin = 0.2, LifeMax = 0.6, SpeedMin = 0, SpeedMax = 4, WindResponse = 0
                    });
                    break;

                case FxBorderSettings.StyleLines:
                    r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.FrameComet, Color = color, Alpha = Math.Clamp(0.3 * I, 0.05, 1), Width = 1.1 * W, Speed = 0.8 * S });
                    r.Layers.Add(new FxLayer
                    {
                        Shape = FxShape.Dot, Region = FxRegion.Edges, Halo = true, Colors = { color, bright },
                        SizeMin = 1.4, SizeMax = 2.6, AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.5, AlphaMax = Math.Clamp(0.95 * I, 0.3, 1),
                        LinkDistance = 70, LinkAlpha = Math.Clamp(0.45 * I, 0.1, 0.9),
                        Rate = 5 * I * scale, Max = (int)Math.Clamp(18 * scale * I, 8, 60), LifeMin = 4, LifeMax = 8,
                        SpeedMin = 4 * S, SpeedMax = 12 * S, Turbulence = 12, WindResponse = 0
                    });
                    break;

                case FxBorderSettings.StyleParticles:
                    r.Layers.Add(new FxLayer
                    {
                        Shape = FxShape.Dot, Region = FxRegion.Edges, Halo = true, Inward = true, Colors = { color, "#FFFFFF" },
                        SizeMin = 1.2, SizeMax = 2.6 * W, AlphaCurve = FxAlphaCurve.FadeOut, AlphaMin = 0.5, AlphaMax = Math.Clamp(0.95 * I, 0.3, 1),
                        Rate = 8 * I * scale, Max = (int)Math.Clamp(26 * scale * I, 10, 70), LifeMin = 1.2, LifeMax = 2.6,
                        SpeedMin = 10 * S, SpeedMax = 30 * S, Turbulence = 18, WindResponse = 0.3
                    });
                    r.Layers.Add(new FxLayer
                    {
                        Shape = FxShape.Spark, Region = FxRegion.Edges, Halo = true, Colors = { bright },
                        SizeMin = 2, SizeMax = 3.5, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.3, AlphaMax = 1,
                        Rate = 1.2 * I * scale, Max = (int)Math.Clamp(6 * scale, 3, 18), LifeMin = 1, LifeMax = 2, SpeedMin = 0, SpeedMax = 3, Spin = 40
                    });
                    break;

                case FxBorderSettings.StyleGlow:
                    r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.Breath, Color = color, Alpha = Math.Clamp(0.3 * I, 0.05, 1), Width = 3 * W, Speed = 0.7 * S });
                    r.Layers.Add(new FxLayer
                    {
                        Shape = FxShape.Glow, Region = FxRegion.Edges, SizeMin = 18, SizeMax = 34, AlphaCurve = FxAlphaCurve.Pulse,
                        AlphaMin = 0.08, AlphaMax = Math.Clamp(0.2 * I, 0.08, 0.5), GlowIntensity = 1.6,
                        Rate = 3 * scale, Max = (int)Math.Clamp(18 * scale, 8, 48), LifeMin = 3, LifeMax = 6, SpeedMin = 0, SpeedMax = 3, WindResponse = 0
                    });
                    break;

                default: // cometa
                    r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.FrameComet, Color = bright, Alpha = Math.Clamp(0.85 * I, 0.1, 1), Width = 2.2 * W, Speed = S });
                    r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.FrameComet, Color = color, Alpha = Math.Clamp(0.5 * I, 0.05, 1), Width = 1.6 * W, Speed = 0.62 * S });
                    break;
            }

            return r.Sanitize();
        }
    }
}
