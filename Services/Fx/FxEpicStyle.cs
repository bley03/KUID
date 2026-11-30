using System;
using System.Collections.Generic;

namespace KUID.Services.Fx
{
    /// <summary>
    /// Acabado «épico» de los temas animados clásicos. La capa 0 de cada receta (su identidad: forma, color y
    /// movimiento) se conserva; aquí solo se le suman capas de profundidad, brillos, destellos y efectos de
    /// superficie para que tengan volumen y no sean una sola capa plana.
    /// Todo es DATO del motor FX (sin código de dibujo) y respeta los límites de <see cref="FxRecipe"/>:
    /// pocas partículas por capa para que el consumo de GPU se mantenga bajo.
    /// </summary>
    internal static class FxEpicStyle
    {
        public static void Apply(string? id, FxRecipe recipe)
        {
            if (recipe == null || string.IsNullOrEmpty(id) || recipe.Layers.Count == 0) return;
            switch (id)
            {
                case "lluvia_matrix": Matrix(recipe); break;
                case "lluvia_carmesi": Rain(recipe); break;
                case "nieve_azul": Snow(recipe); break;
                case "brasas_azules": Embers(recipe); break;
                case "classic_stars": Stars(recipe); break;
                case "luciernagas_doradas": Fireflies(recipe); break;
                case "burbujas_menta": Bubbles(recipe); break;
                case "meteoros_cian": Meteors(recipe); break;
                case "petalos_dorados": Petals(recipe); break;
                case "orbes_ambar": Bokeh(recipe); break;
                case "niebla_violeta": Fog(recipe); break;
                case "aurora_rosa":
                case "aurora_violeta": Aurora(recipe, id); break;
            }
        }

        private static void Matrix(FxRecipe r)
        {
            r.Layers.Add(new FxLayer   // columnas lejanas: más pequeñas, lentas y tenues (profundidad)
            {
                Colors = { "#00C853", "#00A844" }, Shape = FxShape.Glyph, Glyphs = "01アイウエオカキクケコサシスセソ",
                Region = FxRegion.Top, Angle = 90, Spread = 0, SizeMin = 9, SizeMax = 9, TailLength = 7, GridSnapX = 9,
                AlphaCurve = FxAlphaCurve.Constant, AlphaMin = 0.3, AlphaMax = 0.5,
                Rate = 2.6, Max = 28, LifeMin = 16, LifeMax = 22, SpeedMin = 32, SpeedMax = 62, WindResponse = 0
            });
            r.Layers.Add(new FxLayer   // brillo verde bajo la lluvia
            {
                Colors = { "#00FF66" }, Shape = FxShape.Glow, Region = FxRegion.Bottom, SizeMin = 70, SizeMax = 120,
                AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.05, AlphaMax = 0.11, GlowIntensity = 1.5,
                Rate = 0.6, Max = 4, LifeMin = 4, LifeMax = 7, SpeedMin = 0, SpeedMax = 2, WindResponse = 0
            });
        }

        private static void Rain(FxRecipe r)
        {
            r.Layers[0].KillAtFloor = true; r.Layers[0].DeathLayer = 3; r.Layers[0].DeathCount = 3;
            r.Layers.Add(new FxLayer   // 1 · lluvia lejana: más fina y tenue, da profundidad
            {
                Colors = { "#FF9AAE" }, Shape = FxShape.Streak, Region = FxRegion.Top, Angle = 99, Spread = 9,
                SizeMin = 2.2, SizeMax = 4, LineWidth = 0.8, AlphaCurve = FxAlphaCurve.Constant, AlphaMin = 0.14, AlphaMax = 0.32,
                Rate = 26, Max = 60, LifeMin = 1.2, LifeMax = 2.2, SpeedMin = 150, SpeedMax = 220, WindResponse = 0.6
            });
            r.Layers.Add(new FxLayer   // 2 · resplandor rojo en el suelo del panel
            {
                Colors = { "#FF1F4B" }, Shape = FxShape.Glow, Region = FxRegion.Bottom, SizeMin = 46, SizeMax = 90,
                AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.07, AlphaMax = 0.16, GlowIntensity = 1.6,
                Rate = 1.1, Max = 7, LifeMin = 3, LifeMax = 6, SpeedMin = 0, SpeedMax = 3, WindResponse = 0
            });
            r.Layers.Add(new FxLayer   // 3 · salpicaduras al tocar el suelo
            {
                Colors = { "#FF6680", "#FF3B5C" }, Shape = FxShape.Dot, Region = FxRegion.Area, Halo = true, Angle = -90, Spread = 140,
                SizeMin = 0.9, SizeMax = 1.8, AlphaCurve = FxAlphaCurve.FadeOut, AlphaMin = 0.6, AlphaMax = 1,
                Rate = 0, Max = 50, LifeMin = 0.25, LifeMax = 0.5, SpeedMin = 35, SpeedMax = 110, Gravity = 400, WindResponse = 0
            });
            r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.Sweep, Color = "#FF3B5C", Alpha = 0.10, Speed = 0.5 });
        }

        private static void Snow(FxRecipe r)
        {
            r.Wind = 0.12;   // deriva suave de viento
            r.Layers[0].Turbulence = 14; r.Layers[0].WindResponse = 1.4;
            r.Layers.Add(new FxLayer   // copos lejanos: puntitos lentos
            {
                Colors = { "#FFFFFF", "#CFE8FF" }, Shape = FxShape.Dot, Region = FxRegion.Top, Angle = 90, Spread = 40,
                SizeMin = 0.8, SizeMax = 1.8, AlphaCurve = FxAlphaCurve.Constant, AlphaMin = 0.25, AlphaMax = 0.55,
                Rate = 14, Max = 50, LifeMin = 4, LifeMax = 8, SpeedMin = 6, SpeedMax = 14, Gravity = 8,
                SwayAmplitude = 14, SwayFrequency = 0.4, Wrap = true, WindResponse = 1.8
            });
            r.Layers.Add(new FxLayer   // copos cercanos desenfocados (profundidad de campo)
            {
                Colors = { "#DDEEFF", "#BFE3FF" }, Shape = FxShape.Glow, Region = FxRegion.Top, Angle = 90, Spread = 40,
                SizeMin = 5, SizeMax = 10, AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.16, AlphaMax = 0.34, GlowIntensity = 1.2,
                Rate = 1.4, Max = 12, LifeMin = 8, LifeMax = 14, SpeedMin = 22, SpeedMax = 40, Gravity = 6,
                SwayAmplitude = 18, SwayFrequency = 0.3, WindResponse = 2.2
            });
            r.Layers.Add(new FxLayer   // destellos de cristal
            {
                Colors = { "#FFFFFF", "#BFE3FF" }, Shape = FxShape.Spark, Region = FxRegion.Area, Halo = true,
                SizeMin = 2, SizeMax = 4, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.2, AlphaMax = 1, GlowIntensity = 1.4,
                Rate = 1.6, Max = 10, LifeMin = 1, LifeMax = 2.2, SpeedMin = 0, SpeedMax = 2, Spin = 40
            });
            r.Layers.Add(new FxLayer   // luz fría de fondo
            {
                Colors = { "#7DB8FF" }, Shape = FxShape.Glow, Region = FxRegion.Top, SizeMin = 80, SizeMax = 140,
                AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.05, AlphaMax = 0.10, GlowIntensity = 1.5,
                Rate = 0.4, Max = 3, LifeMin = 6, LifeMax = 10, SpeedMin = 0, SpeedMax = 2, WindResponse = 0
            });
        }

        private static void Embers(FxRecipe r)
        {
            var core = r.Layers[0];
            core.GlowIntensity = 2.2; core.Trail = 5; core.LineWidth = 1.1;      // rastro tenue
            core.AlphaCurve = FxAlphaCurve.Flicker; core.AlphaMin = 0.35; core.AlphaMax = 1;   // parpadean
            core.Turbulence = 30; core.Curl = 24;                                // ascenso con turbulencia suave
            core.Colors.Clear(); core.Colors.Add("#3DA9FF"); core.Colors.Add("#22D3EE"); core.Colors.Add("#7DD3FC");
            r.Layers.Add(new FxLayer   // chispas rápidas con estela
            {
                Colors = { "#FFFFFF", "#BFE6FF", "#22D3EE" }, Shape = FxShape.Dot, Region = FxRegion.Bottom, Halo = true, Trail = 6,
                Angle = -90, Spread = 38, SizeMin = 1, SizeMax = 2.2, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.5, AlphaMax = 1,
                Rate = 6, Max = 28, LifeMin = 0.8, LifeMax = 1.8, SpeedMin = 70, SpeedMax = 150, Gravity = -20, Turbulence = 40
            });
            r.Layers.Add(new FxLayer   // lecho de brasas azul en la base
            {
                Colors = { "#1E6BFF" }, Shape = FxShape.Glow, Region = FxRegion.Bottom, SizeMin = 60, SizeMax = 110,
                AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.12, AlphaMax = 0.22, GlowIntensity = 1.8,
                Rate = 0.9, Max = 6, LifeMin = 3, LifeMax = 5, SpeedMin = 0, SpeedMax = 2, WindResponse = 0
            });
        }

        private static void Stars(FxRecipe r)
        {
            r.Layers.Add(new FxLayer   // nebulosa de color
            {
                Colors = { "#6D5BFF", "#2DA8FF", "#C04BFF" }, Shape = FxShape.Cloud, Region = FxRegion.Area,
                SizeMin = 90, SizeMax = 170, AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.04, AlphaMax = 0.09, GlowIntensity = 1.2,
                Rate = 0.25, Max = 5, LifeMin = 14, LifeMax = 22, SpeedMin = 0, SpeedMax = 1.5, Curl = 4, Wrap = true, WindResponse = 0
            });
            r.Layers.Add(new FxLayer   // estrella fugaz ocasional
            {
                Colors = { "#FFFFFF", "#BFE6FF" }, Shape = FxShape.Streak, Region = FxRegion.Top, Angle = 140, Spread = 14,
                SizeMin = 9, SizeMax = 16, Trail = 10, LineWidth = 1.6, AlphaCurve = FxAlphaCurve.FadeOut, AlphaMin = 0.7, AlphaMax = 1,
                Rate = 0.25, Max = 2, LifeMin = 0.9, LifeMax = 1.5, SpeedMin = 380, SpeedMax = 520, WindResponse = 0
            });
            r.Layers.Add(new FxLayer   // destellos en cruz
            {
                Colors = { "#FFFFFF", "#DCE8FF" }, Shape = FxShape.Spark, Region = FxRegion.Area, Halo = true,
                SizeMin = 3, SizeMax = 5, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.3, AlphaMax = 1,
                Rate = 0.5, Max = 5, LifeMin = 1.5, LifeMax = 3, SpeedMin = 0, SpeedMax = 1, Spin = 20
            });
        }

        private static void Fireflies(FxRecipe r)
        {
            r.Layers[0].GlowIntensity = 2.4; r.Layers[0].AlphaMin = 0.08;   // se apagan casi del todo entre destello y destello
            r.Layers.Add(new FxLayer   // destellos diminutos
            {
                Colors = { "#FFF2B0", "#FFFFFF" }, Shape = FxShape.Dot, Region = FxRegion.Area, Halo = true,
                SizeMin = 1, SizeMax = 2, AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.4, AlphaMax = 1,
                Rate = 6, Max = 22, LifeMin = 2.5, LifeMax = 5, SpeedMin = 3, SpeedMax = 10, Curl = 20,
                SwayAmplitude = 12, SwayFrequency = 0.8, Wrap = true
            });
            r.Layers.Add(new FxLayer   // luces grandes y suaves al fondo
            {
                Colors = { "#FFB84D" }, Shape = FxShape.Glow, Region = FxRegion.Area, SizeMin = 26, SizeMax = 50,
                AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.05, AlphaMax = 0.11, GlowIntensity = 1.8,
                Rate = 0.8, Max = 7, LifeMin = 6, LifeMax = 10, SpeedMin = 1, SpeedMax = 4, Curl = 12, Wrap = true
            });
        }

        private static void Bubbles(FxRecipe r)
        {
            r.Layers[0].LineWidth = 1.3;
            // 0 · burbujas (aro + reflejo). Al estallar dejan un anillo (capa 3) y gotitas (capa 4).
            r.Layers[0].DeathLayer = 3; r.Layers[0].DeathCount = 1;
            r.Layers[0].DeathLayer2 = 4; r.Layers[0].DeathCount2 = 6;
            r.Layers.Add(new FxLayer   // 1 · brillo interior de las burbujas
            {
                Colors = { "#BFFFEF" }, Shape = FxShape.Glow, Region = FxRegion.Bottom, Angle = -90, Spread = 24,
                SizeMin = 5, SizeMax = 12, AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.06, AlphaMax = 0.15, GlowIntensity = 1.2,
                Rate = 3, Max = 20, LifeMin = 4, LifeMax = 9, SpeedMin = 8, SpeedMax = 24, Gravity = -4, SwayAmplitude = 10, Wrap = true
            });
            r.Layers.Add(new FxLayer   // 2 · burbujitas diminutas
            {
                Colors = { "#FFFFFF", "#7DFFD9" }, Shape = FxShape.Dot, Region = FxRegion.Bottom, Halo = true, Angle = -90, Spread = 30,
                SizeMin = 1, SizeMax = 2.4, AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.3, AlphaMax = 0.8,
                Rate = 8, Max = 36, LifeMin = 3, LifeMax = 7, SpeedMin = 14, SpeedMax = 34, SwayAmplitude = 8, Wrap = true
            });
            r.Layers.Add(new FxLayer   // 3 · onda del estallido
            {
                Colors = { "#BFFFEF", "#7DFFD9" }, Shape = FxShape.Ring, Region = FxRegion.Area, LineWidth = 1.2,
                SizeMin = 14, SizeMax = 20, SizeCurve = FxSizeCurve.Grow, AlphaCurve = FxAlphaCurve.FadeOut, AlphaMin = 0.6, AlphaMax = 0.9,
                Rate = 0, Max = 16, LifeMin = 0.25, LifeMax = 0.4, SpeedMin = 0, SpeedMax = 0
            });
            r.Layers.Add(new FxLayer   // 4 · gotitas del estallido
            {
                Colors = { "#FFFFFF", "#7DFFD9" }, Shape = FxShape.Dot, Region = FxRegion.Area, Angle = -90, Spread = 360,
                SizeMin = 0.8, SizeMax = 1.6, AlphaCurve = FxAlphaCurve.FadeOut, AlphaMin = 0.6, AlphaMax = 1,
                Rate = 0, Max = 48, LifeMin = 0.3, LifeMax = 0.6, SpeedMin = 25, SpeedMax = 70, Gravity = 140, WindResponse = 0
            });
        }

        private static void Meteors(FxRecipe r)
        {
            r.Layers[0].Trail = 12; r.Layers[0].Halo = true; r.Layers[0].GlowIntensity = 1.6;
            r.Layers[0].ShedLayer = 4; r.Layers[0].ShedRate = 18;     // chispas finas que quedan detrás
            r.Layers.Add(new FxLayer   // 1 · cometas brillantes, raros y rápidos
            {
                Colors = { "#FFFFFF", "#9FFBFF" }, Shape = FxShape.Dot, Region = FxRegion.Top, Halo = true, Trail = 14, LineWidth = 2,
                Angle = 135, Spread = 35, SizeMin = 1.6, SizeMax = 3, AlphaCurve = FxAlphaCurve.FadeOut, AlphaMin = 0.7, AlphaMax = 1,
                Rate = 0.5, Max = 4, LifeMin = 1.2, LifeMax = 2, SpeedMin = 300, SpeedMax = 450, WindResponse = 0,
                ShedLayer = 4, ShedRate = 26
            });
            r.Layers.Add(new FxLayer   // 2 · polvo estelar
            {
                Colors = { "#CFFBFF", "#FFFFFF" }, Shape = FxShape.Dot, Region = FxRegion.Area, Halo = true,
                SizeMin = 0.8, SizeMax = 1.8, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.3, AlphaMax = 0.9,
                Rate = 2, Max = 36, LifeMin = 4, LifeMax = 9, SpeedMin = 0, SpeedMax = 3
            });
            r.Layers.Add(new FxLayer   // 3 · nebulosa azul
            {
                Colors = { "#2563EB", "#22D3EE" }, Shape = FxShape.Cloud, Region = FxRegion.Area, SizeMin = 90, SizeMax = 160,
                AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.04, AlphaMax = 0.08, GlowIntensity = 1.2,
                Rate = 0.25, Max = 4, LifeMin = 12, LifeMax = 18, SpeedMin = 0, SpeedMax = 2, WindResponse = 0
            });
            r.Layers.Add(new FxLayer   // 4 · chispas que sueltan los meteoros
            {
                Colors = { "#9FFBFF", "#FFFFFF", "#22D3EE" }, Shape = FxShape.Dot, Region = FxRegion.Area, Halo = true,
                SizeMin = 0.7, SizeMax = 1.5, AlphaCurve = FxAlphaCurve.FadeOut, AlphaMin = 0.6, AlphaMax = 1,
                Rate = 0, Max = 40, LifeMin = 0.4, LifeMax = 0.9, SpeedMin = 6, SpeedMax = 26, WindResponse = 0
            });
        }

        private static void Petals(FxRecipe r)
        {
            // Pétalos finos de champán: se mecen dibujando espirales (deriva lateral + oscilación vertical de la misma frecuencia).
            var p0 = r.Layers[0];
            p0.Colors.Clear();
            foreach (string c in new[] { "#FFE8B0", "#F6D58F", "#FFD27A", "#F8E3B8", "#FFF1D0" }) p0.Colors.Add(c);
            p0.SwayAmplitude = 28; p0.SwayFrequency = 0.45; p0.Buoyancy = 28 * 2 * Math.PI * 0.45; p0.BuoyancyPeriod = 1 / 0.45;
            p0.Spin = 40; p0.AlphaMin = 0.6; p0.AlphaMax = 0.95;
            r.Layers.Add(new FxLayer   // pétalos lejanos, más pequeños y pálidos
            {
                Colors = { "#F5DEB3", "#FFEFC8" }, Shape = FxShape.Petal, Region = FxRegion.Top, Angle = 90, Spread = 60,
                SizeMin = 2.5, SizeMax = 5, AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.3, AlphaMax = 0.6,
                Rate = 4, Max = 24, LifeMin = 6, LifeMax = 12, SpeedMin = 8, SpeedMax = 18, Gravity = 10, Curl = 14,
                SwayAmplitude = 18, SwayFrequency = 0.4, Buoyancy = 18 * 2 * Math.PI * 0.4, BuoyancyPeriod = 2.5, Spin = 30, Wrap = true
            });
            r.Layers.Add(new FxLayer   // destellos dorados
            {
                Colors = { "#FFE9A8", "#FFFFFF" }, Shape = FxShape.Spark, Region = FxRegion.Area, Halo = true,
                SizeMin = 2, SizeMax = 3.5, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.3, AlphaMax = 1,
                Rate = 1.2, Max = 8, LifeMin = 1, LifeMax = 2.4, SpeedMin = 0, SpeedMax = 2, Spin = 30
            });
            r.Layers.Add(new FxLayer   // luz cálida desde arriba
            {
                Colors = { "#FFD27A" }, Shape = FxShape.Cloud, Region = FxRegion.Top, SizeMin = 100, SizeMax = 160,
                AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.05, AlphaMax = 0.09, GlowIntensity = 1.3,
                Rate = 0.3, Max = 3, LifeMin = 8, LifeMax = 14, SpeedMin = 0, SpeedMax = 2, WindResponse = 0
            });
            r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.Sweep, Color = "#FFD27A", Alpha = 0.09, Speed = 0.4 });
        }

        private static void Bokeh(FxRecipe r)
        {
            // Esferas de luz que respiran despacio (tamaño y brillo), en dos profundidades.
            r.Layers[0].SizeCurve = FxSizeCurve.Pulse; r.Layers[0].AlphaCurve = FxAlphaCurve.Pulse;
            r.Layers[0].LifeMin = 8; r.Layers[0].LifeMax = 14; r.Layers[0].Max = 14;
            r.Layers.Add(new FxLayer   // orbes lejanos: pequeños y tenues
            {
                Colors = { "#FFC46B", "#FFB347" }, Shape = FxShape.Glow, Region = FxRegion.Area,
                SizeMin = 6, SizeMax = 12, SizeCurve = FxSizeCurve.Pulse, AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.18, AlphaMax = 0.4, GlowIntensity = 1.4,
                Rate = 1.6, Max = 16, LifeMin = 6, LifeMax = 11, SpeedMin = 0.5, SpeedMax = 3, Wrap = true
            });
            r.Layers.Add(new FxLayer   // aros de lente
            {
                Colors = { "#FFD79A", "#FFB347" }, Shape = FxShape.Ring, Region = FxRegion.Area, LineWidth = 1,
                SizeMin = 12, SizeMax = 30, AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.12, AlphaMax = 0.30,
                Rate = 1.2, Max = 14, LifeMin = 5, LifeMax = 10, SpeedMin = 1, SpeedMax = 5, Wrap = true
            });
            r.Layers.Add(new FxLayer   // destellos nítidos
            {
                Colors = { "#FFFFFF", "#FFE2B0" }, Shape = FxShape.Dot, Region = FxRegion.Area, Halo = true,
                SizeMin = 1, SizeMax = 2, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.3, AlphaMax = 0.9,
                Rate = 3, Max = 26, LifeMin = 2, LifeMax = 5, SpeedMin = 0, SpeedMax = 3
            });
            r.Layers.Add(new FxLayer   // manchas cálidas grandes
            {
                Colors = { "#FF8A3D" }, Shape = FxShape.Cloud, Region = FxRegion.Area, SizeMin = 50, SizeMax = 90,
                AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.05, AlphaMax = 0.10, GlowIntensity = 1.5,
                Rate = 0.3, Max = 4, LifeMin = 10, LifeMax = 16, SpeedMin = 1, SpeedMax = 4, Wrap = true
            });
        }

        private static void Fog(FxRecipe r)
        {
            // Capas amplias y suaves que envuelven el panel y se desplazan con movimiento orgánico.
            var f0 = r.Layers[0];
            f0.SizeMin = 70; f0.SizeMax = 140; f0.Max = 14; f0.AlphaMin = 0.10; f0.AlphaMax = 0.24;
            f0.LifeMin = 14; f0.LifeMax = 24; f0.Curl = 12; f0.SwayAmplitude = 6; f0.SwayFrequency = 0.1;
            r.Layers.Add(new FxLayer   // motas de polvo en suspensión
            {
                Colors = { "#E9D5FF", "#B79CFF" }, Shape = FxShape.Dot, Region = FxRegion.Area, Halo = true,
                SizeMin = 0.8, SizeMax = 1.8, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.25, AlphaMax = 0.8,
                Rate = 3, Max = 30, LifeMin = 3, LifeMax = 7, SpeedMin = 1, SpeedMax = 5, Curl = 10
            });
            r.Layers.Add(new FxLayer   // resplandor violeta profundo en la base
            {
                Colors = { "#7C3AED" }, Shape = FxShape.Glow, Region = FxRegion.Bottom, SizeMin = 60, SizeMax = 110,
                AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.06, AlphaMax = 0.12, GlowIntensity = 1.6,
                Rate = 0.6, Max = 5, LifeMin = 6, LifeMax = 10, SpeedMin = 0, SpeedMax = 2, WindResponse = 0
            });
            r.Layers.Add(new FxLayer   // bruma lila muy amplia
            {
                Colors = { "#C4A7FF", "#D946EF" }, Shape = FxShape.Cloud, Region = FxRegion.Area, SizeMin = 110, SizeMax = 190,
                AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.05, AlphaMax = 0.11,
                Rate = 0.3, Max = 5, LifeMin = 16, LifeMax = 26, SpeedMin = 1, SpeedMax = 3, Curl = 8, Wrap = true
            });
            r.Surfaces.Add(new FxSurface { Kind = FxSurfaceKind.Vignette, Color = "#8B5CF6", Alpha = 0.3 });
        }

        private static void Aurora(FxRecipe r, string id)
        {
            bool violet = id == "aurora_violeta";
            // Cortinas superpuestas con ritmos distintos: la base (rosa neón) conserva su color y se le suman dos más.
            r.Surfaces.Add(new FxSurface
            {
                Kind = FxSurfaceKind.Aurora, Color = violet ? "#F472B6" : "#8B5CF6", Alpha = 0.5,
                Amplitude = 44, Frequency = 0.14, Segments = 36, Width = 3
            });
            r.Surfaces.Add(new FxSurface
            {
                Kind = FxSurfaceKind.Aurora, Color = violet ? "#38BDF8" : "#E91E8C", Alpha = 0.36,
                Amplitude = 62, Frequency = 0.09, Segments = 40, Width = 2.6
            });
            r.Layers.Add(new FxLayer   // estrellas que titilan detrás de las cortinas
            {
                Colors = { "#FFFFFF", "#CFE8FF" }, Shape = FxShape.Dot, Region = FxRegion.Area, Halo = true,
                SizeMin = 0.8, SizeMax = 1.8, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.3, AlphaMax = 0.9,
                Rate = 3, Max = 34, LifeMin = 3, LifeMax = 7, SpeedMin = 0, SpeedMax = 2
            });
            r.Layers.Add(new FxLayer
            {
                Colors = { "#FFFFFF" }, Shape = FxShape.Spark, Region = FxRegion.Area, Halo = true,
                SizeMin = 2.5, SizeMax = 4, AlphaCurve = FxAlphaCurve.Flicker, AlphaMin = 0.3, AlphaMax = 1,
                Rate = 0.5, Max = 5, LifeMin = 1.5, LifeMax = 3, SpeedMin = 0, SpeedMax = 1, Spin = 20
            });
        }
    }
}
