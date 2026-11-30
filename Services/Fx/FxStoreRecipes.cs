using System;
using System.Collections.Generic;

namespace KUID.Services.Fx
{
    /// <summary>
    /// Recetas exclusivas de la tienda (no vienen con la aplicación: se instalan como <c>tienda_&lt;id&gt;.kuid</c>).
    /// Cada una usa una combinación de reglas que los efectos incluidos no tienen. LÓGICA PURA.
    /// </summary>
    public static class FxStoreRecipes
    {
        private static readonly Dictionary<string, FxRecipe> Map = new(StringComparer.Ordinal);

        public static bool Contains(string? id) => !string.IsNullOrEmpty(id) && Map.ContainsKey(id);

        /// <summary>JSON del archivo .kuid de la receta (vacío si el id no existe).</summary>
        public static string Json(string? id) =>
            !string.IsNullOrEmpty(id) && Map.TryGetValue(id, out var r) ? r.ToJson() : string.Empty;

        public static bool TryGet(string? id, out FxRecipe recipe)
        {
            recipe = new FxRecipe();
            if (string.IsNullOrEmpty(id) || !Map.TryGetValue(id, out var r)) return false;
            return FxRecipe.TryParse(r.ToJson(), out recipe, out _);
        }

        static FxStoreRecipes()
        {
            // Tormenta eléctrica: lluvia oblicua en tres capas de profundidad (lejos tenue y fina, cerca nítida y larga),
            // gotas que salpican al llegar al suelo, relámpagos ramificados con iluminación del cielo y rayo extra al hacer clic.
            Add("tormenta", "Tormenta eléctrica", new FxRecipe
            {
                Colors = { "#9CC4FF", "#C7DBFF" }, Fps = 60, Warmup = 3,
                Layers =
                {
                    new FxLayer   // 0 · lluvia lejana
                    {
                        Colors = { "#7FA6DD" },
                        Shape = FxShape.Streak, Region = FxRegion.Top, Angle = 104, Spread = 4,
                        SizeMin = 3.5, SizeMax = 6, LineWidth = 0.7, AlphaMin = 0.12, AlphaMax = 0.28, AlphaCurve = FxAlphaCurve.Constant,
                        Rate = 60, Max = 70, LifeMin = 0.9, LifeMax = 1.5, SpeedMin = 230, SpeedMax = 300
                    },
                    new FxLayer   // 1 · lluvia media (salpica poco)
                    {
                        Shape = FxShape.Streak, Region = FxRegion.Top, Angle = 105, Spread = 4,
                        SizeMin = 6, SizeMax = 9, LineWidth = 1.0, AlphaMin = 0.28, AlphaMax = 0.5, AlphaCurve = FxAlphaCurve.Constant,
                        Rate = 38, Max = 50, LifeMin = 3, LifeMax = 4, SpeedMin = 380, SpeedMax = 470,
                        KillAtFloor = true, DeathLayer = 3, DeathCount = 2
                    },
                    new FxLayer   // 2 · lluvia cercana: más gruesa, brillante y larga
                    {
                        Colors = { "#E3EDFF", "#C7DBFF" },
                        Shape = FxShape.Streak, Region = FxRegion.Top, Angle = 106, Spread = 4,
                        SizeMin = 9, SizeMax = 13, LineWidth = 1.6, AlphaMin = 0.55, AlphaMax = 0.9, AlphaCurve = FxAlphaCurve.Constant,
                        Rate = 22, Max = 30, LifeMin = 3, LifeMax = 4, SpeedMin = 560, SpeedMax = 720,
                        KillAtFloor = true, DeathLayer = 3, DeathCount = 4
                    },
                    new FxLayer   // 3 · salpicaduras
                    {
                        Colors = { "#DDE8FF" },
                        Shape = FxShape.Dot, Region = FxRegion.Area, Angle = -90, Spread = 150,
                        SizeMin = 0.8, SizeMax = 1.6, AlphaMin = 0.5, AlphaMax = 0.95, AlphaCurve = FxAlphaCurve.FadeOut,
                        Rate = 0, Max = 60, LifeMin = 0.28, LifeMax = 0.5, SpeedMin = 40, SpeedMax = 120,
                        Gravity = 420, WindResponse = 0
                    },
                    new FxLayer   // 4 · destello ambiental
                    {
                        Colors = { "#FFFFFF", "#DDE8FF" },
                        Shape = FxShape.Glow, Region = FxRegion.Area, SizeMin = 90, SizeMax = 170,
                        AlphaMin = 0.18, AlphaMax = 0.34, AlphaCurve = FxAlphaCurve.FadeOut,
                        Rate = 0.3, Max = 3, LifeMin = 0.22, LifeMax = 0.42, SpeedMin = 0, SpeedMax = 0, BurstOnClick = 1
                    }
                },
                Surfaces =
                {
                    new FxSurface { Kind = FxSurfaceKind.Lightning, Color = "#DDE8FF", Frequency = 0.3, Amplitude = 110, Segments = 20, Alpha = 0.9, Width = 2.2, ClickBolt = true },
                    new FxSurface { Kind = FxSurfaceKind.Lightning, Color = "#B9CCFF", Frequency = 0.17, Amplitude = 90, Segments = 16, Alpha = 0.6, Width = 1.6 }
                }
            });

            // Hojas de otoño: hojas con silueta, tallo y nervadura que cabecean al caer en zigzag y huyen del cursor.
            Add("hojas_otono", "Hojas de otoño", new FxRecipe
            {
                Colors = { "#F59E0B", "#C2410C", "#D97706", "#FBBF24", "#B45309" }, Warmup = 8,
                Layers =
                {
                    new FxLayer   // 0 · hojas cercanas
                    {
                        Shape = FxShape.Leaf, Region = FxRegion.Top, Angle = 90, Spread = 60,
                        SizeMin = 5, SizeMax = 9, Spin = 90, AlphaMin = 0.78, AlphaMax = 1, AlphaCurve = FxAlphaCurve.FadeInOut,
                        Rate = 2.6, Max = 26, LifeMin = 9, LifeMax = 15, SpeedMin = 16, SpeedMax = 34,
                        Gravity = 10, Turbulence = 50, Curl = 30, SwayAmplitude = 34, SwayFrequency = 0.45,
                        TurbulenceScale = 0.014, Drag = 0.5, WindResponse = 2.2,
                        Attract = -520, CursorRadius = 130
                    },
                    new FxLayer   // 1 · hojas lejanas, más pequeñas y tenues
                    {
                        Colors = { "#B45309", "#92400E", "#D97706" },
                        Shape = FxShape.Leaf, Region = FxRegion.Top, Angle = 90, Spread = 60,
                        SizeMin = 2.5, SizeMax = 4.5, Spin = 60, AlphaMin = 0.3, AlphaMax = 0.55, AlphaCurve = FxAlphaCurve.FadeInOut,
                        Rate = 3, Max = 24, LifeMin = 11, LifeMax = 18, SpeedMin = 9, SpeedMax = 20,
                        Gravity = 6, Turbulence = 36, Curl = 20, SwayAmplitude = 22, SwayFrequency = 0.35,
                        Drag = 0.5, WindResponse = 1.6, Attract = -260, CursorRadius = 90
                    }
                },
                Surfaces = { new FxSurface { Kind = FxSurfaceKind.Vignette, Color = "#F59E0B", Alpha = 0.16 } }
            });

            // Latido: pulso doble «lub-dub» con ondas que se desvanecen al crecer, un núcleo que late con él y borde reactivo.
            // Al hacer clic el corazón se acelera unos segundos.
            Add("latido", "Latido", new FxRecipe
            {
                Colors = { "#FF4D6D", "#FF8FA3" }, Warmup = 3,
                Layers =
                {
                    new FxLayer   // 0 · ondas expansivas, una por latido
                    {
                        Shape = FxShape.Ring, Region = FxRegion.Center, LineWidth = 2,
                        SizeMin = 170, SizeMax = 230, SizeCurve = FxSizeCurve.Grow, AlphaCurve = FxAlphaCurve.FadeOut,
                        Max = 8, LifeMin = 1.6, LifeMax = 2.0, SpeedMin = 0, SpeedMax = 0, AlphaMin = 0.75, AlphaMax = 1,
                        BeatPeriod = 1.0, BeatGap = 0.28, BurstOnClick = 1
                    },
                    new FxLayer   // 1 · destello del núcleo en cada latido
                    {
                        Shape = FxShape.Glow, Region = FxRegion.Center, GlowIntensity = 1.6,
                        SizeMin = 60, SizeMax = 72, SizeCurve = FxSizeCurve.Grow, AlphaCurve = FxAlphaCurve.FadeOut,
                        Max = 6, LifeMin = 0.55, LifeMax = 0.65, SpeedMin = 0, SpeedMax = 0, AlphaMin = 0.5, AlphaMax = 0.65,
                        BeatPeriod = 1.0, BeatGap = 0.28, BurstOnClick = 1
                    },
                    new FxLayer   // 2 · núcleo suave que respira
                    {
                        Shape = FxShape.Glow, Region = FxRegion.Center, SizeMin = 30, SizeMax = 40,
                        SizeCurve = FxSizeCurve.Pulse, AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.2, AlphaMax = 0.3,
                        Rate = 0.6, Max = 2, LifeMin = 4, LifeMax = 6, SpeedMin = 0, SpeedMax = 0
                    }
                },
                Surfaces =
                {
                    new FxSurface { Kind = FxSurfaceKind.Vignette, Color = "#FF4D6D", Alpha = 0.22 },
                    new FxSurface { Kind = FxSurfaceKind.Breath, Color = "#FF4D6D", Speed = 3.14, Alpha = 0.42, Width = 2.5 }
                }
            });

            // Lámpara de lava: manchas de cera que suben y bajan, se deforman, se unen por un cuello al acercarse y se separan.
            Add("lampara_lava", "Lámpara de lava", new FxRecipe
            {
                Colors = { "#FB7185", "#F97316", "#FACC15" }, Warmup = 8, BehindIcons = true,
                Layers =
                {
                    new FxLayer   // 0 · cera
                    {
                        Shape = FxShape.Blob, Region = FxRegion.Area, Angle = 90, Spread = 360, Bounce = true,
                        SizeMin = 12, SizeMax = 40, AlphaMin = 0.55, AlphaMax = 0.8, AlphaCurve = FxAlphaCurve.FadeInOut,
                        Rate = 1.2, Max = 12, LifeMin = 40, LifeMax = 70, SpeedMin = 0, SpeedMax = 5,
                        Buoyancy = 16, BuoyancyPeriod = 16, Drag = 0.2, Turbulence = 8, Curl = 6, TurbulenceScale = 0.006, WindResponse = 0.2
                    },
                    new FxLayer   // 1 · calor del fondo
                    {
                        Colors = { "#F97316", "#FB7185" },
                        Shape = FxShape.Glow, Region = FxRegion.Bottom, SizeMin = 120, SizeMax = 200, GlowIntensity = 1.3,
                        SizeCurve = FxSizeCurve.Pulse, AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.12, AlphaMax = 0.26,
                        Rate = 0.4, Max = 3, LifeMin = 8, LifeMax = 12, SpeedMin = 0, SpeedMax = 0
                    }
                }
            });

            // Escarcha: cristales facetados que giran despacio, polvo helado, destellos y una viñeta fría en los bordes.
            Add("escarcha", "Escarcha", new FxRecipe
            {
                Colors = { "#E0F2FE", "#BAE6FD", "#FFFFFF" }, Warmup = 8,
                Layers =
                {
                    new FxLayer   // 0 · cristales
                    {
                        Shape = FxShape.Crystal, Region = FxRegion.Top, Angle = 90, Spread = 50, Halo = true,
                        SizeMin = 5, SizeMax = 11, Spin = 28, AlphaMin = 0.5, AlphaMax = 0.95, AlphaCurve = FxAlphaCurve.FadeInOut,
                        Rate = 1.6, Max = 18, LifeMin = 10, LifeMax = 18, SpeedMin = 8, SpeedMax = 20,
                        Turbulence = 10, Curl = 6, SwayAmplitude = 10, SwayFrequency = 0.2, Drag = 0.3, Attract = -140, CursorRadius = 90
                    },
                    new FxLayer   // 1 · polvo helado
                    {
                        Colors = { "#FFFFFF", "#E0F2FE" },
                        Shape = FxShape.Dot, Region = FxRegion.Area, Halo = true, SizeMin = 0.7, SizeMax = 1.6,
                        AlphaMin = 0.3, AlphaMax = 0.9, AlphaCurve = FxAlphaCurve.Flicker,
                        Rate = 10, Max = 50, LifeMin = 4, LifeMax = 9, SpeedMin = 6, SpeedMax = 16, Angle = 90, Spread = 80, Turbulence = 14
                    },
                    new FxLayer   // 2 · destellos de hielo
                    {
                        Colors = { "#FFFFFF" },
                        Shape = FxShape.Spark, Region = FxRegion.Area, SizeMin = 2, SizeMax = 4, Spin = 30, LineWidth = 1,
                        AlphaMin = 0.5, AlphaMax = 1, AlphaCurve = FxAlphaCurve.Pulse,
                        Rate = 1.2, Max = 8, LifeMin = 1, LifeMax = 2, SpeedMin = 0, SpeedMax = 0
                    }
                },
                Surfaces =
                {
                    new FxSurface { Kind = FxSurfaceKind.Vignette, Color = "#BAE6FD", Alpha = 0.5 },
                    new FxSurface { Kind = FxSurfaceKind.Breath, Color = "#BAE6FD", Speed = 0.5, Alpha = 0.2, Width = 2.5 }
                }
            });

            // Fuegos artificiales: cohetes con estela que suben y estallan en ráfagas radiales (un color por explosión).
            // Un clic lanza la explosión justo donde pulsas.
            Add("fuegos_artificiales", "Fuegos artificiales", new FxRecipe
            {
                Colors = { "#FF6B6B", "#FFD93D", "#6BCB77", "#4D96FF", "#C77DFF" }, Fps = 60, Warmup = 2,
                Layers =
                {
                    new FxLayer   // 0 · cohetes
                    {
                        Shape = FxShape.Dot, Region = FxRegion.Bottom, Angle = -90, Spread = 18, Halo = true, Trail = 9, LineWidth = 1.6,
                        SizeMin = 1.6, SizeMax = 2.4, AlphaCurve = FxAlphaCurve.Constant, AlphaMin = 1, AlphaMax = 1,
                        Rate = 0.65, Max = 4, LifeMin = 8, LifeMax = 9, SpeedMin = 200, SpeedMax = 260,
                        Gravity = 190, WindResponse = 0, ApexMin = 0.38, ApexMax = 0.72, DeathAtApex = true,
                        DeathLayer = 1, DeathCount = 46, DeathLayer2 = 2, DeathCount2 = 1
                    },
                    new FxLayer   // 1 · chispas de la explosión
                    {
                        Shape = FxShape.Dot, Region = FxRegion.Cursor, Halo = true, Trail = 6, LineWidth = 1.2,
                        SizeMin = 1.3, SizeMax = 2.3, AlphaCurve = FxAlphaCurve.FadeOut,
                        Rate = 0, Max = 120, LifeMin = 0.9, LifeMax = 1.6, SpeedMin = 50, SpeedMax = 150,
                        Gravity = 85, Drag = 1.5, WindResponse = 0, BurstOnClick = 54
                    },
                    new FxLayer   // 2 · fogonazo
                    {
                        Shape = FxShape.Glow, Region = FxRegion.Cursor, SizeMin = 60, SizeMax = 90, GlowIntensity = 1.3,
                        AlphaMin = 0.35, AlphaMax = 0.5, AlphaCurve = FxAlphaCurve.FadeOut,
                        Rate = 0, Max = 6, LifeMin = 0.25, LifeMax = 0.4, SpeedMin = 0, SpeedMax = 0, BurstOnClick = 1
                    },
                    new FxLayer   // 3 · estrellas de fondo
                    {
                        Colors = { "#FFFFFF" },
                        Shape = FxShape.Dot, SizeMin = 0.8, SizeMax = 1.6, AlphaMin = 0.35, AlphaMax = 0.9,
                        AlphaCurve = FxAlphaCurve.Flicker, Rate = 2.5, Max = 14, LifeMin = 3, LifeMax = 6, SpeedMin = 0, SpeedMax = 0
                    }
                }
            });
        }

        private static void Add(string id, string name, FxRecipe r)
        {
            r.Id = id; r.Name = name;
            r.Sanitize();
            Map[id] = r;
        }
    }
}
