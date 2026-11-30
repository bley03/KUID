using System;
using KUID.Services;

namespace KUID.Services.Fx
{
    /// <summary>Converts a purchased classic particle item to the shared recipe format without changing its store record.</summary>
    public static class FxLegacyRecipeFactory
    {
        public static FxRecipe? CreateBuiltinTheme(string? theme)
        {
            string key = theme?.Trim().ToLowerInvariant() ?? string.Empty;
            FxRecipe recipe = key switch
            {
                "pulse" => new FxRecipe { Id = "classic_pulse", Name = "Pulso clásico", Colors = { "#5B9CF6" },
                    Layers = { new FxLayer { Shape = FxShape.Glow, Region = FxRegion.Center, SizeMin = 24, SizeMax = 42, SizeCurve = FxSizeCurve.Pulse, AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.2, AlphaMax = 0.55, Rate = 0.6, Max = 2, LifeMin = 3, LifeMax = 4, SpeedMin = 0, SpeedMax = 0 } },
                    Surfaces = { new FxSurface { Kind = FxSurfaceKind.Wave, Color = "#5B9CF6", Frequency = 0.65, Amplitude = 90, Alpha = 0.4 } } },
                "glow" => new FxRecipe { Id = "classic_glow", Name = "Resplandor clásico", Colors = { "#5B9CF6" },
                    Layers = { new FxLayer { Shape = FxShape.Glow, Region = FxRegion.Edges, SizeMin = 8, SizeMax = 20, SizeCurve = FxSizeCurve.Pulse, AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.18, AlphaMax = 0.48, Rate = 1.2, Max = 8, LifeMin = 5, LifeMax = 8, SpeedMin = 0, SpeedMax = 2, GlowIntensity = 2 } },
                    Surfaces = { new FxSurface { Kind = FxSurfaceKind.Breath, Color = "#5B9CF6", Alpha = 0.45, Width = 3 } } },
                "electric" => new FxRecipe { Id = "classic_electric", Name = "Electricidad clásica", Colors = { "#FFFF00", "#B9F3FF" },
                    Layers = { new FxLayer { Shape = FxShape.Lightning, Region = FxRegion.Edges, SizeMin = 8, SizeMax = 18, Rate = 2, Max = 8, LifeMin = 0.2, LifeMax = 0.6, SpeedMin = 0, SpeedMax = 4, AlphaCurve = FxAlphaCurve.Flicker } },
                    Surfaces = { new FxSurface { Kind = FxSurfaceKind.Lightning, Color = "#FFFF00", Frequency = 1.5, Amplitude = 36, Segments = 14, Alpha = 0.8 } } },
                "matrix" => new FxRecipe { Id = "classic_matrix", Name = "Matrix clásico", Colors = { "#00FF41", "#B7FFCA" },
                    Layers = { new FxLayer { Shape = FxShape.Glyph, Glyphs = "01アイウエオカキクケコ", Region = FxRegion.Top, Angle = 90, Spread = 5, SizeMin = 8, SizeMax = 15, Rate = 8, Max = 70, LifeMin = 4, LifeMax = 8, SpeedMin = 35, SpeedMax = 90, AlphaCurve = FxAlphaCurve.FadeOut } } },
                "fire" => new FxRecipe { Id = "classic_fire", Name = "Fuego clásico", Colors = { "#FF6000", "#FFB52E", "#FFE27A" },
                    Layers = { new FxLayer { Shape = FxShape.Cloud, Region = FxRegion.Bottom, Angle = -90, Spread = 45, SizeMin = 8, SizeMax = 24, Rate = 7, Max = 48, LifeMin = 1.5, LifeMax = 4, SpeedMin = 12, SpeedMax = 55, Gravity = -22, Curl = 28, AlphaCurve = FxAlphaCurve.FadeOut, GlowIntensity = 1.5 } } },
                "aurora" => new FxRecipe { Id = "classic_aurora", Name = "Aurora clásica", Colors = { "#3DFFB0", "#38BDF8", "#C084FC" },
                    Layers = { new FxLayer { Shape = FxShape.Cloud, Region = FxRegion.Area, SizeMin = 20, SizeMax = 46, Rate = 1.8, Max = 14, LifeMin = 6, LifeMax = 12, SpeedMin = 1, SpeedMax = 6, Curl = 18, SwayAmplitude = 20, AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.16, AlphaMax = 0.38, GlowIntensity = 1.6, Wrap = true } },
                    Surfaces = { new FxSurface { Kind = FxSurfaceKind.Aurora, Color = "#3DFFB0", Frequency = 0.2, Amplitude = 30, Alpha = 0.4 } } },
                "rain" => new FxRecipe { Id = "classic_rain", Name = "Lluvia clásica", Colors = { "#60A0FF", "#9CC4FF" },
                    Layers = { new FxLayer { Shape = FxShape.Streak, Region = FxRegion.Top, Angle = 94, Spread = 12, SizeMin = 5, SizeMax = 11, Rate = 20, Max = 110, LifeMin = 1, LifeMax = 2.5, SpeedMin = 150, SpeedMax = 280, AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.35, AlphaMax = 0.7, WindResponse = 1.6 } } },
                "stars" => new FxRecipe { Id = "classic_stars", Name = "Estrellas clásicas", Colors = { "#FFFFE0", "#FFFFFF" },
                    Layers = { new FxLayer { Shape = FxShape.Dot, Halo = true, Region = FxRegion.Area, SizeMin = 1, SizeMax = 3, Rate = 1.7, Max = 48, LifeMin = 4, LifeMax = 10, SpeedMin = 0, SpeedMax = 3, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.2, AlphaMax = 0.95, Wrap = true } } },
                _ => null!
            };
            if (recipe == null) return null;
            FxEpicStyle.Apply(recipe.Id, recipe);   // «Cielo estrellado» usa classic_stars
            recipe.Description = "Equivalente KUID FX del tema clásico «" + key + "».";
            return recipe.Sanitize();
        }

        public static bool TryCreate(StoreItem? item, out FxRecipe recipe)
        {
            recipe = new FxRecipe();
            if (item is null || !AnimationThemes.TryParseTypeName(item.Type, out ParticleKind kind)) return false;

            double speed = Math.Clamp(double.IsFinite(item.Speed) ? item.Speed : 1.0, 0.1, 4.0);
            double density = Math.Clamp(double.IsFinite(item.Density) ? item.Density : 1.0, 0.0, 3.0);
            double rate = 7 * density;
            double scale = Math.Clamp(speed, 0.2, 3);
            var layer = new FxLayer { Colors = { item.Color } };
            var result = new FxRecipe
            {
                Id = item.Id,
                Name = item.Name,
                Description = item.Description,
                Colors = { item.Color },
                Warmup = 2,
                Layers = { layer }
            };

            switch (kind)
            {
                case ParticleKind.Rain when item.Id == "lluvia_matrix":
                    // Matrix is a legible field of falling glyphs, not a recolored rain streak.
                    // Columnas alineadas en una rejilla: cabeza casi blanca y cola de caracteres que se apaga hacia arriba.
                    Configure(layer, FxShape.Glyph, FxRegion.Top, 3.4 * density, 34, 13, 13, 60 * scale, 120 * scale);
                    layer.Glyphs = "01アイウエオカキクケコサシスセソ";
                    layer.Angle = 90; layer.Spread = 0; layer.AlphaCurve = FxAlphaCurve.Constant;
                    layer.AlphaMin = 0.85; layer.AlphaMax = 1;
                    layer.LifeMin = 14; layer.LifeMax = 20;
                    layer.TailLength = 9; layer.GridSnapX = 13;
                    layer.WindResponse = 0;
                    result.Colors.Clear(); result.Colors.Add("#00FF66"); result.Colors.Add("#A8FFB8"); result.Colors.Add("#00C853");
                    layer.Colors.Clear(); layer.Colors.AddRange(result.Colors);
                    break;
                case ParticleKind.Rain when item.Id == "lluvia_carmesi":
                    // Trazos carmesí con cabeza brillante que salpican al llegar al suelo (la capa de salpicaduras la añade FxEpicStyle).
                    Configure(layer, FxShape.Streak, FxRegion.Top, 24 * density, 55, 3.5, 6, 300 * scale, 430 * scale);
                    layer.Angle = 98; layer.Spread = 8; layer.LineWidth = 1.9; layer.Halo = true; layer.GlowIntensity = 1.5;
                    layer.LifeMin = 3; layer.LifeMax = 4;
                    layer.AlphaCurve = FxAlphaCurve.Constant; layer.AlphaMin = 0.55; layer.AlphaMax = 0.95;
                    layer.WindResponse = 0.8;
                    break;
                case ParticleKind.Rain:
                    Configure(layer, FxShape.Streak, FxRegion.Top, rate * 3, 120, 2.4 * scale, 4.2 * scale, 190 * scale, 300 * scale);
                    layer.Angle = 100; layer.Spread = 9; layer.LineWidth = 1.4;
                    layer.AlphaCurve = FxAlphaCurve.FadeInOut; layer.AlphaMin = 0.42; layer.AlphaMax = 0.88;
                    break;
                case ParticleKind.Snow:
                    Configure(layer, FxShape.Flake, FxRegion.Top, rate, 70, 3, 7, 10 * scale, 25 * scale);
                    layer.Gravity = 12; layer.SwayAmplitude = 26; layer.SwayFrequency = 0.45; layer.Spin = 24;
                    break;
                case ParticleKind.Embers:
                    Configure(layer, FxShape.Glow, FxRegion.Bottom, rate * 0.7, 44, 3, 8, 12 * scale, 34 * scale);
                    layer.Angle = -90; layer.Spread = 55; layer.Gravity = -14; layer.Curl = 18; layer.GlowIntensity = 1.6; layer.AlphaCurve = FxAlphaCurve.FadeOut;
                    break;
                case ParticleKind.Starfield:
                    Configure(layer, FxShape.Dot, FxRegion.Area, rate * 0.45, 52, 1, 3, 0, 4 * scale);
                    layer.AlphaCurve = FxAlphaCurve.Flicker; layer.AlphaMin = 0.35; layer.AlphaMax = 1; layer.Halo = true; layer.Wrap = true;
                    break;
                case ParticleKind.Aurora:
                    Configure(layer, FxShape.Glow, FxRegion.Area, 0.65 * density, 8, 28, 58, 1 * scale, 4 * scale);
                    layer.Curl = item.Id == "aurora_rosa" ? 14 : 25;
                    layer.SwayAmplitude = item.Id == "aurora_rosa" ? 12 : 22;
                    layer.SwayFrequency = item.Id == "aurora_rosa" ? 0.12 : 0.2;
                    layer.GlowIntensity = 1.7; layer.AlphaCurve = FxAlphaCurve.FadeInOut;
                    layer.AlphaMin = 0.1; layer.AlphaMax = 0.24;
                    result.Surfaces.Add(new FxSurface
                    {
                        Kind = FxSurfaceKind.Aurora, Color = item.Color, Alpha = 0.72,
                        Amplitude = item.Id == "aurora_rosa" ? 38 : 52,
                        Frequency = item.Id == "aurora_rosa" ? 0.11 : 0.17,
                        Segments = 42, Width = item.Id == "aurora_rosa" ? 3.6 : 4.6
                    });
                    break;
                case ParticleKind.Fireflies:
                    Configure(layer, FxShape.Glow, FxRegion.Area, rate, 46, 3, 8, 4 * scale, 16 * scale);
                    layer.Curl = 28; layer.SwayAmplitude = 20; layer.SwayFrequency = 0.7; layer.AlphaCurve = FxAlphaCurve.Pulse; layer.AlphaMin = 0.3; layer.AlphaMax = 1; layer.GlowIntensity = 1.8; layer.Wrap = true;
                    break;
                case ParticleKind.Bubbles:
                    Configure(layer, FxShape.Ring, FxRegion.Bottom, rate, 48, 4, 11, 8 * scale, 24 * scale);
                    layer.Angle = -90; layer.Spread = 24; layer.Gravity = -4; layer.SwayAmplitude = 10; layer.SwayFrequency = 0.35; layer.SizeCurve = FxSizeCurve.Grow; layer.AlphaCurve = FxAlphaCurve.FadeInOut;
                    // Burbujas con aro, reflejo y estallido: al llegar arriba, al acabar su vida o al hacer clic sobre ellas.
                    layer.Halo = true; layer.LifeMin = 6; layer.LifeMax = 11; layer.KillAtCeiling = true; layer.ClickKillRadius = 22;
                    break;
                case ParticleKind.Meteors:
                    Configure(layer, FxShape.Streak, FxRegion.Top, rate * 0.25, 30, 5, 12, 170 * scale, 300 * scale);
                    layer.Angle = 135; layer.Spread = 35; layer.Trail = 8; layer.LineWidth = 1.8; layer.AlphaCurve = FxAlphaCurve.FadeOut;
                    break;
                case ParticleKind.Petals:
                    Configure(layer, FxShape.Petal, FxRegion.Top, rate, 54, 4, 9, 12 * scale, 30 * scale);
                    layer.Gravity = 16; layer.Curl = 20; layer.SwayAmplitude = 25; layer.SwayFrequency = 0.5; layer.Spin = 55; layer.Wrap = true;
                    break;
                case ParticleKind.Bokeh:
                    Configure(layer, FxShape.Cloud, FxRegion.Area, rate * 0.35, 24, 18, 38, 1 * scale, 5 * scale);
                    layer.GlowIntensity = 1.8; layer.AlphaCurve = FxAlphaCurve.FadeInOut; layer.AlphaMin = 0.18; layer.AlphaMax = 0.42; layer.Wrap = true;
                    break;
                case ParticleKind.Fog:
                    Configure(layer, FxShape.Cloud, FxRegion.Area, rate * 0.28, 22, 24, 48, 1, 3);
                    layer.Curl = 8; layer.GlowIntensity = 1.3; layer.AlphaCurve = FxAlphaCurve.FadeInOut; layer.AlphaMin = 0.14; layer.AlphaMax = 0.3; layer.Wrap = true;
                    result.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.Fog, Color = item.Color, Alpha = 0.8, Amplitude = 90, Frequency = 0.12 });
                    break;
            }

            FxEpicStyle.Apply(item.Id, result);   // capas de profundidad y brillo sobre la identidad de cada tema
            result.Sanitize();
            recipe = result;
            return true;
        }

        private static void Configure(FxLayer layer, FxShape shape, FxRegion region, double rate, int max,
            double sizeMin, double sizeMax, double speedMin, double speedMax)
        {
            layer.Shape = shape; layer.Region = region; layer.Rate = rate; layer.Max = max;
            layer.SizeMin = sizeMin; layer.SizeMax = sizeMax; layer.SpeedMin = speedMin; layer.SpeedMax = speedMax;
            layer.LifeMin = 3; layer.LifeMax = 8; layer.AlphaCurve = FxAlphaCurve.FadeInOut;
        }
    }
}
