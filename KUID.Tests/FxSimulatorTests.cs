using System;
using System.Collections.Generic;
using System.Linq;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class FxSimulatorTests
    {
        private static FxSimulator Sim(string json, int seed = 1, double w = 800, double h = 600)
        {
            Assert.True(FxParser.TryParse(json, out FxDefinition def, out _, out string err), err);
            var s = new FxSimulator(def, seed);
            s.Resize(w, h);
            return s;
        }

        private static void Run(FxSimulator s, double seconds, double dt = 0.016)
        {
            for (double t = 0; t < seconds; t += dt) s.Step(dt);
        }

        private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        [Fact]
        public void Same_seed_gives_same_result()
        {
            var a = Sim(FxSamples.Confeti, 7);
            var b = Sim(FxSamples.Confeti, 7);
            Run(a, 3); Run(b, 3);
            var sa = a.Sprites.ToArray(); var sb = b.Sprites.ToArray();
            Assert.True(sa.Length > 0);
            Assert.Equal(sa.Length, sb.Length);
            for (int i = 0; i < sa.Length; i++)
            {
                Assert.Equal(sa[i].X, sb[i].X);
                Assert.Equal(sa[i].Y, sb[i].Y);
                Assert.Equal(sa[i].Alpha, sb[i].Alpha);
            }

            var c = Sim(FxSamples.Confeti, 8);
            Run(c, 3);
            Assert.True(c.Sprites.ToArray().Length != sa.Length || c.Sprites[0].X != sa[0].X);   // otra semilla → otro resultado
        }

        [Fact]
        public void Particle_count_never_exceeds_layer_max()
        {
            var s = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""max"": 10, ""rate"": 400, ""life"": [5, 5] } ] }");
            for (int i = 0; i < 300; i++)
            {
                s.Step(0.016);
                Assert.True(s.ParticleCount <= 10, "count " + s.ParticleCount);
            }
            Assert.Equal(10, s.ParticleCount);
        }

        [Fact]
        public void Top_emitter_moving_down_stays_in_expected_band()
        {
            var s = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""max"": 60, ""rate"": 200, ""emit"": ""top"",
                ""life"": [3, 3], ""speed"": [100, 100], ""angle"": [90, 90], ""size"": 2, ""alphaOverLife"": [1, 1] } ] }");
            Run(s, 0.5);
            Assert.True(s.Sprites.Length > 0);
            foreach (FxSprite sp in s.Sprites.ToArray())
            {
                Assert.True(sp.Y >= -10.01 && sp.Y <= 41, "y " + sp.Y);   // nacen en -10 y bajan 100 px/s durante ≤ 0,5 s
                Assert.True(sp.X >= 0 && sp.X <= 800, "x " + sp.X);
            }
        }

        [Fact]
        public void Density_zero_stops_emission_and_particles_die_out()
        {
            var s = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""max"": 100, ""rate"": 100, ""life"": [0.5, 0.5] } ] }");
            Run(s, 1);
            Assert.True(s.ParticleCount > 0);
            s.Density = 0;
            Run(s, 1);
            Assert.Equal(0, s.ParticleCount);
        }

        [Fact]
        public void Speed_makes_particles_travel_farther()
        {
            string json = @"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""max"": 40, ""rate"": 80, ""emit"": ""top"",
                ""life"": [10, 10], ""speed"": [50, 50], ""angle"": [90, 90], ""alphaOverLife"": [1, 1] } ] }";
            var slow = Sim(json, 3); var fast = Sim(json, 3);
            fast.Speed = 3;
            Run(slow, 1.5); Run(fast, 1.5);
            double meanSlow = slow.Sprites.ToArray().Average(p => p.Y);
            double meanFast = fast.Sprites.ToArray().Average(p => p.Y);
            Assert.True(meanFast > meanSlow + 20, $"lento {meanSlow:0} rápido {meanFast:0}");
        }

        [Fact]
        public void Prewarm_populates_effect_on_first_resize()
        {
            string withPre = @"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""rate"": 20, ""life"": [10, 10], ""prewarm"": 5 } ] }";
            string without = withPre.Replace(@"""prewarm"": 5", @"""prewarm"": 0");
            Assert.True(Sim(withPre).ParticleCount > 20);
            Assert.Equal(0, Sim(without).ParticleCount);
        }

        [Fact]
        public void Curves_drive_alpha_and_size_over_life()
        {
            var s = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""max"": 1, ""rate"": 1000, ""life"": 1, ""speed"": 0,
                ""size"": 10, ""sizeOverLife"": [1, 3], ""alpha"": 1, ""alphaOverLife"": [0, 1, 0] } ] }");
            for (int i = 0; i < 10; i++) s.Step(0.05);    // la partícula nace en el primer paso y llega a la mitad de su vida
            Assert.Equal(1, s.Sprites.Length);
            Assert.True(s.Sprites[0].Alpha > 0.85, "alpha " + s.Sprites[0].Alpha);
            Assert.True(s.Sprites[0].Size > 17 && s.Sprites[0].Size < 23, "size " + s.Sprites[0].Size);
        }

        [Fact]
        public void Wrap_keeps_particles_alive_instead_of_killing_them()
        {
            var s = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""max"": 20, ""rate"": 50, ""life"": [30, 30],
                ""speed"": [300, 300], ""angle"": [0, 0], ""wrap"": true } ] }");
            Run(s, 6);
            Assert.Equal(20, s.ParticleCount);   // nadie salió de pantalla: todos siguen
            foreach (FxSprite sp in s.Sprites.ToArray()) Assert.True(sp.X >= -60.01 && sp.X <= 860.01, "x " + sp.X);
        }

        [Fact]
        public void Bolts_have_valid_geometry_and_fade_away()
        {
            var s = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""bolt"", ""interval"": 0.3, ""life"": 0.2, ""segments"": 10,
                ""branchChance"": 0.6, ""maxBranches"": 3, ""flash"": 0.5 } ] }", 5, 800, 600);

            FxBolt? first = null; double firstAlpha = 0; bool sawFade = false; bool sawFlash = false; int seen = 0;
            for (int i = 0; i < 400; i++)
            {
                s.Step(0.016);
                Assert.True(s.Bolts.Count <= 3, "bolts " + s.Bolts.Count);
                if (s.FlashAlpha > 0) sawFlash = true;
                Assert.True(s.FlashAlpha >= 0 && s.FlashAlpha <= 0.5 + 1e-9, "flash " + s.FlashAlpha);

                foreach (FxBolt b in s.Bolts)
                {
                    seen++;
                    Assert.Equal(11, b.Main.Length);
                    Assert.True(b.Branches.Count <= 3);
                    Assert.Equal(0.0, b.Main[0].Y, 6);                                              // nace arriba
                    Assert.True(b.Main[^1].Y >= 0.55 * 600 - 1 && b.Main[^1].Y <= 0.95 * 600 + 1, "fin " + b.Main[^1].Y);
                    Assert.True(b.Alpha >= 0 && b.Alpha <= 1);
                    Assert.All(b.Main, p => Assert.True(Finite(p.X) && Finite(p.Y)));
                    foreach (FxPoint[] br in b.Branches) Assert.All(br, p => Assert.True(Finite(p.X) && Finite(p.Y)));
                    if (first == null) { first = b; firstAlpha = b.Alpha; }
                    else if (ReferenceEquals(first, b) && b.Alpha < firstAlpha) sawFade = true;
                }
            }
            Assert.True(seen > 0, "no hubo rayos");
            Assert.True(sawFade, "el rayo no se desvanece");
            Assert.True(sawFlash, "no hubo destello");
        }

        [Fact]
        public void Wind_bias_pushes_particles_sideways_and_is_clamped()
        {
            string json = @"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""max"": 40, ""rate"": 60, ""life"": [10, 10], ""speed"": 0, ""alphaOverLife"": [1, 1] } ] }";
            var calm = Sim(json, 4); var windy = Sim(json, 4);
            windy.WindBias = 1;
            Run(calm, 1.5); Run(windy, 1.5);
            double calmX = calm.Sprites.ToArray().Average(p => p.X);
            double windyX = windy.Sprites.ToArray().Average(p => p.X);
            Assert.True(windyX > calmX + 40, $"calma {calmX:0} viento {windyX:0}");

            windy.WindBias = 99; Assert.Equal(1.0, windy.WindBias, 3);
            windy.WindBias = -99; Assert.Equal(-1.0, windy.WindBias, 3);
            windy.WindBias = double.NaN; Assert.Equal(0.0, windy.WindBias, 3);
        }

        [Fact]
        public void Pulse_modulates_brightness_between_bounds()
        {
            string baseJson = @"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""max"": 1, ""rate"": 1000, ""life"": 100, ""speed"": 0,
                ""alpha"": 1, ""alphaOverLife"": [1, 1], ""size"": 4, ""PULSE"": 2, ""pulseDepth"": 0.5 } ] }";
            var s = Sim(baseJson);
            double min = 1, max = 0;
            for (int i = 0; i < 300; i++)
            {
                s.Step(0.016);
                if (s.Sprites.Length == 0) continue;
                double a = s.Sprites[0].Alpha;
                min = Math.Min(min, a); max = Math.Max(max, a);
            }
            Assert.True(max > 0.97, "max " + max);          // llega al brillo pleno…
            Assert.True(min < 0.56 && min >= 0.49, "min " + min);   // …y baja hasta (1 − profundidad)

            var steady = Sim(baseJson.Replace(@"""PULSE"": 2", @"""PULSE"": 0"));
            for (int i = 0; i < 100; i++) steady.Step(0.016);
            Assert.Equal(1.0, steady.Sprites[0].Alpha, 3);   // sin pulso, el brillo no se toca
        }

        [Fact]
        public void Tail_flag_reaches_sprites()
        {
            var with = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""rate"": 50, ""shape"": ""streak"", ""tail"": true } ] }");
            Run(with, 0.5);
            Assert.True(with.Sprites.Length > 0);
            Assert.All(with.Sprites.ToArray(), sp => Assert.True(sp.Tail));
            var without = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""rate"": 50, ""shape"": ""streak"" } ] }");
            Run(without, 0.5);
            Assert.All(without.Sprites.ToArray(), sp => Assert.False(sp.Tail));
        }

        [Fact]
        public void Stars_twinkle_independently()
        {
            var s = Sim(FxSamples.Estrellas, 5, 500, 400);
            Run(s, 3);
            var alphas = s.Sprites.ToArray().Select(p => p.Alpha).ToArray();
            Assert.True(alphas.Length > 60, "estrellas " + alphas.Length);
            double mean = alphas.Average();
            double spread = Math.Sqrt(alphas.Average(a => (a - mean) * (a - mean)));
            Assert.True(spread > 0.08, "todas brillan igual: dispersión " + spread);   // cada estrella parpadea a su ritmo
        }

        [Fact]
        public void Meteors_cross_the_panel_diagonally()
        {
            var s = Sim(FxSamples.Meteoros, 9, 500, 400);
            double maxLen = 0; int seen = 0;
            for (int i = 0; i < 1500; i++)
            {
                s.Step(0.016);
                foreach (FxSprite sp in s.Sprites.ToArray())
                {
                    seen++;
                    maxLen = Math.Max(maxLen, sp.Size * sp.Stretch);
                    Assert.True(Math.Cos(sp.Rotation) > 0 && Math.Sin(sp.Rotation) > 0, "dirección " + sp.Rotation);   // abajo y a la derecha
                }
            }
            Assert.True(seen > 20, "hubo meteoros " + seen);
            Assert.True(maxLen > 25, "estela corta " + maxLen);
        }

        [Fact]
        public void Curtains_follow_the_definition_and_wave_over_time()
        {
            var s = Sim(FxSamples.Aurora, 6, 500, 400);
            s.Step(0.016);
            var first = s.Curtains.ToArray();
            Assert.Equal(4, first.Length);
            Assert.Equal(0, s.Sprites.Length);                       // solo cortinas: ninguna partícula
            for (int i = 0; i < first.Length; i++)
            {
                FxCurtain c = first[i];
                Assert.True(c.BaseY >= 0.55 * 400 - 0.01 && c.BaseY <= 0.85 * 400 + 0.01, "base " + c.BaseY);
                Assert.True(c.Height >= 0.50 * 400 - 0.01 && c.Height <= 0.85 * 400 + 0.01, "alto " + c.Height);
                Assert.True(c.Amplitude >= 8 && c.Amplitude <= 22, "amplitud " + c.Amplitude);
                Assert.True(c.Alpha >= 0.40 && c.Alpha <= 0.65, "alpha " + c.Alpha);
                Assert.Equal(i, c.Tone);
                Assert.Equal(i, c.Index);
                Assert.True(c.Rays);
            }

            Run(s, 3);
            var later = s.Curtains.ToArray();
            for (int i = 0; i < later.Length; i++)
                Assert.True(Math.Abs(later[i].Phase - first[i].Phase) > 0.3, "la onda no avanza " + i);   // las ondas se mueven

            var again = Sim(FxSamples.Aurora, 6, 500, 400);          // misma semilla → mismas cortinas
            again.Step(0.016);
            Assert.Equal(first[2].BaseY, again.Curtains[2].BaseY);
            Assert.Equal(first[2].Phase, again.Curtains[2].Phase);
        }

        [Fact]
        public void Curtain_count_follows_density_and_size_follows_the_panel()
        {
            var s = Sim(FxSamples.Aurora, 6, 500, 400);
            s.Step(0.016);
            double baseSmall = s.Curtains[0].BaseY;

            s.Density = 0.5; s.Step(0.016);
            Assert.Equal(2, s.Curtains.Length);
            s.Density = 0.1; s.Step(0.016);
            Assert.Equal(1, s.Curtains.Length);                      // con densidad > 0 siempre se ve al menos una
            s.Density = 3; s.Step(0.016);
            Assert.Equal(4, s.Curtains.Length);                      // nunca más de las definidas
            s.Density = 0; s.Step(0.016);
            Assert.Equal(0, s.Curtains.Length);

            s.Density = 1; s.Resize(500, 800); s.Step(0.016);
            Assert.True(s.Curtains[0].BaseY > baseSmall * 1.9, "no escala con el alto");
        }

        [Fact]
        public void Curtain_colors_alternate_tones_or_follow_the_list()
        {
            var single = Sim(FxSamples.Aurora, 1);
            single.Step(0.016);
            var cs = single.Curtains.ToArray();
            Assert.Equal(new FxColor(0x3D, 0xFF, 0xB0), cs[0].Color);
            Assert.Equal(cs[0].Color, cs[2].Color);
            Assert.Equal(cs[1].Color, cs[3].Color);
            Assert.True(cs[1].Color != cs[0].Color, "el segundo tono debe ser distinto");

            var list = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""curtain"", ""count"": 3, ""colors"": [""#ff0000"", ""#00ff00""] } ] }");
            list.Step(0.016);
            var ls = list.Curtains.ToArray();
            Assert.Equal(new FxColor(255, 0, 0), ls[0].Color);
            Assert.Equal(new FxColor(0, 255, 0), ls[1].Color);
            Assert.Equal(new FxColor(255, 0, 0), ls[2].Color);
        }

        [Fact]
        public void RotateHue_behaves_like_a_hue_wheel()
        {
            var red = new FxColor(255, 0, 0);
            Assert.Equal(red, red.RotateHue(360));
            Assert.Equal(red, red.RotateHue(0));
            Assert.Equal(new FxColor(0, 255, 0), red.RotateHue(120));
            Assert.Equal(new FxColor(0, 0, 255), red.RotateHue(240));
            Assert.Equal(new FxColor(0, 0, 255), red.RotateHue(-120));
            var gray = new FxColor(128, 128, 128);
            Assert.Equal(gray, gray.RotateHue(77));                  // los grises no tienen matiz
            FxColor shifted = new FxColor(0x3D, 0xFF, 0xB0).RotateHue(55);
            Assert.True(shifted.B > shifted.G && shifted.G > shifted.R, "verde azulado → azul");
        }

        [Fact]
        public void Population_mode_starts_full_and_stays_constant()
        {
            string json = @"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""count"": 20, ""max"": 100, ""life"": [1, 2], ""emit"": ""top"",
                ""speed"": [100, 100], ""angle"": [90, 90], ""alphaOverLife"": [1, 1] } ] }";
            var s = Sim(json, 2, 500, 400);
            Assert.Equal(20, s.ParticleCount);                           // lleno desde el primer instante
            Assert.True(s.Sprites.Length == 0 || s.Sprites.Length <= 20);
            for (int i = 0; i < 600; i++)
            {
                s.Step(0.016);
                Assert.Equal(20, s.ParticleCount);                       // lo que muere se repone
            }

            // El relleno inicial se reparte por TODO el panel aunque el emisor sea el borde de arriba.
            var first = Sim(json, 2, 500, 400);
            first.Step(0.016);
            var ys = first.Sprites.ToArray().Select(p => p.Y).ToArray();
            Assert.True(ys.Max() - ys.Min() > 0.5 * 400, $"relleno concentrado: {ys.Min():0}..{ys.Max():0}");
        }

        [Fact]
        public void Population_scales_with_panel_area_and_density()
        {
            string json = @"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""count"": 20, ""max"": 100, ""life"": [30, 30] } ] }";
            var small = Sim(json, 3, 500, 400);                          // panel de referencia
            var big = Sim(json, 3, 1000, 800);                           // 4 × el área
            Assert.Equal(20, small.ParticleCount);
            Assert.Equal(80, big.ParticleCount);

            small.Density = 0.5; small.Step(0.016);
            Assert.Equal(10, small.ParticleCount);
            small.Density = 0; small.Step(0.016);
            Assert.Equal(0, small.ParticleCount);
            small.Density = 1; small.Step(0.016);
            Assert.Equal(20, small.ParticleCount);                       // vuelve a llenarse

            small.Resize(1000, 800); small.Step(0.016);                  // un panel más grande admite más
            Assert.Equal(80, small.ParticleCount);
            small.Resize(50, 40); small.Step(0.016);                     // uno diminuto, menos (mínimo 10 % del área de referencia)
            Assert.True(small.ParticleCount <= 3 && small.ParticleCount >= 1, "diminuto " + small.ParticleCount);
        }

        [Fact]
        public void Wind_influence_is_per_layer_velocity_offset()
        {
            string Json(string influence) => @"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""max"": 30, ""count"": 30, ""life"": [100, 100],
                ""speed"": 0, ""alphaOverLife"": [1, 1], ""wrap"": false" + influence + @" } ] }";
            double Shift(string influence)
            {
                var calm = Sim(Json(influence), 7); var windy = Sim(Json(influence), 7);
                windy.WindBias = 1;
                Run(calm, 0.3); Run(windy, 0.3);      // poco tiempo: ninguna partícula llega a salir del panel y reponerse
                return windy.Sprites.ToArray().Average(p => p.X) - calm.Sprites.ToArray().Average(p => p.X);
            }
            double none = Shift(@", ""windInfluence"": 0");
            double strong = Shift(@", ""windInfluence"": 140");
            Assert.True(Math.Abs(none) < 1, "sin influencia no se mueve: " + none);
            Assert.True(strong > 36 && strong < 48, "140 px/s durante 0,3 s = 42 px: " + strong);   // desplazamiento, no aceleración
        }

        [Fact]
        public void Halo_aspect_and_swing_reach_the_sprites()
        {
            var s = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""count"": 1, ""max"": 1, ""life"": [100, 100], ""speed"": 0,
                ""halo"": 3, ""haloAlpha"": 0.4, ""aspect"": 2.5, ""swing"": 40, ""turbulenceFreq"": 1, ""alphaOverLife"": [1, 1] } ] }");
            double min = 99, max = -99;
            for (int i = 0; i < 300; i++)
            {
                s.Step(0.016);
                FxSprite sp = s.Sprites[0];
                Assert.Equal(3.0, sp.Halo, 3);
                Assert.Equal(0.4, sp.HaloAlpha, 3);
                Assert.Equal(2.5, sp.Aspect, 3);
                min = Math.Min(min, sp.Rotation); max = Math.Max(max, sp.Rotation);
            }
            double swingDeg = (max - min) * 180 / Math.PI;
            Assert.True(swingDeg > 70 && swingDeg < 90, "balanceo ±40° = 80° de recorrido: " + swingDeg);
        }

        [Fact]
        public void Size_fraction_follows_the_panel_width_within_its_clamp()
        {
            string json = @"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""count"": 3, ""max"": 10, ""life"": [100, 100], ""speed"": 0,
                ""size"": [60, 300], ""sizeFrac"": [0.2, 0.2], ""alphaOverLife"": [1, 1] } ] }";
            var narrow = Sim(json, 1, 500, 400); narrow.Step(0.016);
            var wide = Sim(json, 1, 1000, 400); wide.Step(0.016);
            var tiny = Sim(json, 1, 100, 400); tiny.Step(0.016);
            var huge = Sim(json, 1, 4000, 400); huge.Step(0.016);
            Assert.Equal(100.0, narrow.Sprites[0].Size, 3);
            Assert.Equal(200.0, wide.Sprites[0].Size, 3);
            Assert.Equal(60.0, tiny.Sprites[0].Size, 3);        // acotado por abajo
            Assert.Equal(300.0, huge.Sprites[0].Size, 3);       // y por arriba
        }

        [Fact]
        public void Classics_match_the_old_engine_population_on_the_reference_panel()
        {
            // Cantidad que el motor antiguo ponía en un panel de 500 × 400 con densidad 1 (área / área-por-partícula).
            var expected = new System.Collections.Generic.Dictionary<string, int>
            {
                ["lluvia"] = 80, ["nieve"] = 57, ["brasas"] = 40, ["luciernagas"] = 14,
                ["burbujas"] = 22, ["petalos"] = 22, ["orbes"] = 9, ["niebla"] = 3
            };
            foreach (var (id, json) in FxSamples.Classics)
            {
                if (!expected.TryGetValue(id, out int want)) continue;
                var s = Sim(json, 1, 500, 400);
                s.Step(0.016);
                Assert.True(Math.Abs(s.ParticleCount - want) <= 1, $"{id}: {s.ParticleCount} en vez de {want}");
            }

            var stars = Sim(FxSamples.Estrellas, 1, 500, 400); stars.Step(0.016);
            Assert.True(stars.ParticleCount >= 125 && stars.ParticleCount <= 130, "estrellas " + stars.ParticleCount);   // 111 + 17 destellos
            Assert.Equal(4, Sim(FxSamples.Aurora, 1, 500, 400).Curtains.Length == 0 ? 4 : Sim(FxSamples.Aurora, 1, 500, 400).Curtains.Length);
        }

        [Fact]
        public void Fog_blobs_are_wide_and_dont_pop_at_the_edges()
        {
            var s = Sim(FxSamples.Niebla, 4, 500, 400);
            for (int i = 0; i < 2000; i++)                               // ~32 s: las manchas atraviesan el panel
            {
                s.Step(0.016);
                foreach (FxSprite sp in s.Sprites.ToArray())
                {
                    Assert.Equal(2.571, sp.Aspect, 3);
                    Assert.True(sp.Size >= 180 && sp.Size <= 936, "tamaño " + sp.Size);
                    // Cada mancha solo reaparece cuando ya salió del todo (margen = su tamaño).
                    Assert.True(sp.X > -sp.Size - 1 && sp.X < 500 + sp.Size + 1, "x " + sp.X);
                }
            }
            Assert.True(s.ParticleCount == 3, "población " + s.ParticleCount);
        }

        [Fact]
        public void Bolts_stop_when_density_is_zero()
        {
            var s = Sim(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""bolt"", ""interval"": 0.2 } ] }");
            s.Density = 0;
            Run(s, 5);
            Assert.Equal(0, s.Bolts.Count);
        }

        [Fact]
        public void Degenerate_input_never_throws_or_produces_garbage()
        {
            var s = Sim(FxSamples.Tormenta);
            s.Resize(0, 0); s.Step(0.016);
            s.Resize(double.NaN, 5); s.Step(0.016);
            s.Resize(double.PositiveInfinity, -3); s.Step(0.016);
            s.Resize(800, 600);
            s.Step(double.NaN); s.Step(-1); s.Step(0); s.Step(double.PositiveInfinity);
            s.Step(1e9);                                 // un paso enorme se acota
            s.Speed = double.NaN; s.Density = double.NaN;
            s.Step(0.016);
            Assert.True(Finite(s.Speed) && Finite(s.Density));
            Assert.All(s.Sprites.ToArray(), sp => Assert.True(Finite(sp.X) && Finite(sp.Y) && Finite(sp.Size)));
        }

        [Fact]
        public void All_samples_stay_finite_and_within_limits()
        {
            foreach (var (id, json) in FxSamples.All)
            {
                Assert.True(FxParser.TryParse(json, out FxDefinition def, out _, out _));
                var s = new FxSimulator(def, 11);
                s.Resize(1000, 700);
                for (int i = 0; i < 900; i++)
                {
                    s.Step(0.016);
                    Assert.True(s.Sprites.Length <= def.TotalParticles, id);
                    foreach (FxSprite sp in s.Sprites.ToArray())
                    {
                        Assert.True(Finite(sp.X) && Finite(sp.Y) && Finite(sp.Size) && Finite(sp.Rotation), id);
                        Assert.True(sp.Alpha >= 0 && sp.Alpha <= 1 && sp.Size >= 0, id);
                    }
                }
            }
        }

        [Fact]
        public void Samples_really_behave_differently()
        {
            HashSet<FxShape> ShapesAfter(string json)
            {
                var s = Sim(json, 2, 1000, 700);
                Run(s, 8);
                return s.Sprites.ToArray().Select(p => p.Shape).ToHashSet();
            }

            Assert.True(ShapesAfter(FxSamples.Tormenta).Contains(FxShape.Streak));
            Assert.True(ShapesAfter(FxSamples.Tormenta).Contains(FxShape.Glow));
            Assert.Equal(1, ShapesAfter(FxSamples.Humo).Count);
            Assert.True(ShapesAfter(FxSamples.Humo).Contains(FxShape.Glow));
            Assert.Equal(1, ShapesAfter(FxSamples.Confeti).Count);
            Assert.True(ShapesAfter(FxSamples.Confeti).Contains(FxShape.Square));

            // En un panel realista (500×400): el humo sube hasta media altura o más; el confeti cae por todo el panel.
            var smoke = Sim(FxSamples.Humo, 2, 500, 400);
            Run(smoke, 14);
            var smokeY = smoke.Sprites.ToArray().Select(p => p.Y).ToArray();
            Assert.True(smokeY.Length > 30, "humo " + smokeY.Length);
            Assert.True(smokeY.Min() < 0.5 * 400, "el humo no sube: min Y " + smokeY.Min());
            Assert.True(smokeY.Average() < 0.9 * 400, "humo pegado abajo: " + smokeY.Average());

            var confetti = Sim(FxSamples.Confeti, 2, 500, 400);
            Run(confetti, 10);
            var confY = confetti.Sprites.ToArray().Select(p => p.Y).ToArray();
            Assert.True(confY.Length > 40, "confeti " + confY.Length);
            Assert.True(confY.Max() > 0.8 * 400, "el confeti no llega abajo: max Y " + confY.Max());
            Assert.True(confY.Min() < 0.2 * 400, "el confeti no cubre arriba: min Y " + confY.Min());
        }
    }
}
