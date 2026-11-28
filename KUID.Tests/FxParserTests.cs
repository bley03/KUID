using System;
using System.Linq;
using System.Text;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class FxParserTests
    {
        private static FxDefinition Parse(string json, out int skipped)
        {
            Assert.True(FxParser.TryParse(json, out FxDefinition def, out skipped, out string err), err);
            return def;
        }

        [Fact]
        public void Samples_are_valid()
        {
            foreach (var (id, json) in FxSamples.All)
            {
                var def = Parse(json, out int skipped);
                Assert.Equal(0, skipped);
                Assert.NotEmpty(def.Layers);
                Assert.True(def.TotalParticles <= FxParser.MaxTotalParticles, id);
            }
            Assert.Equal(3, Parse(FxSamples.Tormenta, out _).Layers.Count);
            Assert.NotNull(Parse(FxSamples.Tormenta, out _).Layers.OfType<FxBoltLayer>().FirstOrDefault());
        }

        [Fact]
        public void Rejects_bad_documents()
        {
            string[] bad =
            {
                "", "   ", "no es json", "[]", "7",
                @"{ ""layers"": [ { ""type"": ""particles"" } ] }",                               // sin engine
                @"{ ""engine"": 1, ""layers"": [ { ""type"": ""particles"" } ] }",                // engine distinto
                @"{ ""engine"": ""2"", ""layers"": [ { ""type"": ""particles"" } ] }",
                @"{ ""engine"": 2 }",
                @"{ ""engine"": 2, ""layers"": ""no"" }",
                @"{ ""engine"": 2, ""layers"": [] }",
                @"{ ""engine"": 2, ""layers"": [ { ""type"": ""holograma"" }, 5, { } ] }"           // ninguna capa válida
            };
            foreach (string json in bad)
                Assert.False(FxParser.TryParse(json, out _, out _, out string e), json);
        }

        [Fact]
        public void Skips_invalid_layers_but_keeps_valid_ones()
        {
            var def = Parse(@"{ ""engine"": 2, ""layers"": [
                { ""type"": ""particles"", ""rate"": ""muchas"" },
                { ""type"": ""bolt"", ""segments"": [1] },
                { ""type"": ""particles"", ""life"": [1,2,3] },
                { ""type"": ""particles"", ""wrap"": ""si"" },
                { ""type"": ""future-thing"" },
                { ""type"": ""particles"", ""rate"": 5 } ] }", out int skipped);
            Assert.Equal(1, def.Layers.Count);
            Assert.Equal(5, skipped);
            Assert.Equal(5.0, ((FxParticleLayer)def.Layers[0]).Rate, 3);
        }

        [Fact]
        public void Clamps_values_into_safe_ranges()
        {
            var def = Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"",
                ""max"": 99999, ""rate"": 1e9, ""gravity"": -1e9, ""drag"": 99, ""size"": [-5, 99999],
                ""life"": 0, ""prewarm"": 500, ""stretch"": 1000, ""alpha"": [2, -1] } ] }", out _);
            var p = (FxParticleLayer)def.Layers[0];
            Assert.Equal(FxParser.MaxParticlesPerLayer, p.Max);
            Assert.Equal(400.0, p.Rate, 3);
            Assert.Equal(-600.0, p.Gravity, 3);
            Assert.Equal(5.0, p.Drag, 3);
            Assert.Equal(0.5, p.Size.Min, 3);
            Assert.Equal(1000.0, p.Size.Max, 3);
            Assert.Equal(0.05, p.Life.Min, 3);
            Assert.Equal(10.0, p.Prewarm, 3);
            Assert.Equal(30.0, p.Stretch, 3);
            Assert.Equal(0.0, p.Alpha.Min, 3);     // [2,-1] → acotado y ordenado
            Assert.Equal(1.0, p.Alpha.Max, 3);
        }

        [Fact]
        public void Ranges_accept_number_or_pair_in_any_order()
        {
            var p = (FxParticleLayer)Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"",
                ""life"": 3, ""speed"": [90, 10], ""size"": [7] } ] }", out _).Layers[0];
            Assert.Equal(3.0, p.Life.Min, 3);
            Assert.Equal(3.0, p.Life.Max, 3);
            Assert.Equal(10.0, p.Speed.Min, 3);
            Assert.Equal(90.0, p.Speed.Max, 3);
            Assert.Equal(7.0, p.Size.Min, 3);
            Assert.Equal(7.0, p.Size.Max, 3);
        }

        [Fact]
        public void Curves_from_numbers_pairs_and_unsorted_points()
        {
            var even = (FxParticleLayer)Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""alphaOverLife"": [0, 1, 0] } ] }", out _).Layers[0];
            Assert.Equal(0.0, even.AlphaOverLife.Eval(0), 3);
            Assert.Equal(1.0, even.AlphaOverLife.Eval(0.5), 3);
            Assert.Equal(0.5, even.AlphaOverLife.Eval(0.25), 3);
            Assert.Equal(0.0, even.AlphaOverLife.Eval(1), 3);

            var pairs = (FxParticleLayer)Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"",
                ""sizeOverLife"": [[1, 4], [0, 1], [0.5, 2]] } ] }", out _).Layers[0];
            Assert.Equal(1.0, pairs.SizeOverLife.Eval(0), 3);
            Assert.Equal(2.0, pairs.SizeOverLife.Eval(0.5), 3);
            Assert.Equal(4.0, pairs.SizeOverLife.Eval(1), 3);
            Assert.Equal(4.0, pairs.SizeOverLife.Eval(9), 3);      // fuera de rango: se mantiene el último valor

            var many = (FxParticleLayer)Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"",
                ""sizeOverLife"": [1,1,1,1,1,1,1,1,1,1,1,1] } ] }", out _).Layers[0];
            Assert.Equal(FxParser.MaxCurvePoints, many.SizeOverLife.Count);

            Assert.False(FxParser.TryParse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""alphaOverLife"": [] } ] }", out _, out _, out _));
            Assert.False(FxParser.TryParse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""alphaOverLife"": [0, [1,1]] } ] }", out _, out _, out _));
        }

        [Fact]
        public void Colors_shapes_and_emitters_are_tolerant()
        {
            var p = (FxParticleLayer)Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"",
                ""colors"": [""f80"", ""no-color"", 5, ""#00ff00"", ""#111"", ""#222"", ""#333"", ""#444""],
                ""colorTo"": ""#000000"", ""shape"": ""HOLOGRAMA"", ""emit"": ""TOP"" } ] }", out _).Layers[0];
            Assert.Equal(FxParser.MaxColors, p.Colors.Count);
            Assert.Equal(new FxColor(0xFF, 0x88, 0x00), p.Colors[0]);
            Assert.Equal(new FxColor(0x00, 0xFF, 0x00), p.Colors[1]);
            Assert.True(p.ColorTo.HasValue);
            Assert.Equal(FxShape.Circle, p.Shape);           // forma desconocida → círculo, no se pierde la capa
            Assert.Equal(FxEmitter.Top, p.Emitter);          // sin distinguir mayúsculas

            var none = (FxParticleLayer)Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""colors"": [""x""], ""shape"": ""3"" } ] }", out _).Layers[0];
            Assert.Equal(1, none.Colors.Count);
            Assert.Equal(FxColor.White, none.Colors[0]);
            Assert.Equal(FxShape.Circle, none.Shape);        // los números no valen como nombre de enum
        }

        [Fact]
        public void Property_names_ignore_case_and_unknown_fields_are_ignored()
        {
            var def = Parse(@"{ ""ENGINE"": 2, ""Name"": ""  Mi efecto "", ""Layers"": [ { ""Type"": ""Particles"", ""RATE"": 7, ""campo_nuevo"": true } ], ""otro"": 1 }", out int skipped);
            Assert.Equal(0, skipped);
            Assert.Equal("Mi efecto", def.Name);
            Assert.Equal(7.0, ((FxParticleLayer)def.Layers[0]).Rate, 3);
        }

        [Fact]
        public void Limits_layers_and_total_particles()
        {
            var sb = new StringBuilder(@"{ ""engine"": 2, ""layers"": [");
            for (int i = 0; i < 10; i++) { if (i > 0) sb.Append(','); sb.Append(@"{ ""type"": ""particles"", ""max"": 300 }"); }
            sb.Append("] }");
            var def = Parse(sb.ToString(), out int skipped);
            Assert.Equal(FxParser.MaxLayers, def.Layers.Count);
            Assert.Equal(4, skipped);
            Assert.True(def.TotalParticles <= FxParser.MaxTotalParticles, "total " + def.TotalParticles);
            Assert.True(def.Layers.OfType<FxParticleLayer>().All(l => l.Max >= 1));
        }

        [Fact]
        public void Bolt_layer_is_parsed_and_clamped()
        {
            var b = (FxBoltLayer)Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""bolt"", ""segments"": 500, ""branchChance"": 9,
                ""maxBranches"": 99, ""flash"": 5, ""color"": ""#ff0000"", ""interval"": [10, 1] } ] }", out _).Layers[0];
            Assert.Equal(24, b.Segments);
            Assert.Equal(0.6, b.BranchChance, 3);
            Assert.Equal(8, b.MaxBranches);
            Assert.Equal(0.8, b.Flash, 3);
            Assert.Equal(new FxColor(255, 0, 0), b.Color);
            Assert.Equal(1.0, b.Interval.Min, 3);
            Assert.Equal(10.0, b.Interval.Max, 3);
        }

        [Fact]
        public void Detects_engine_v2_and_reads_behind_flag()
        {
            Assert.True(FxParser.IsEngineV2(FxSamples.Humo));
            Assert.True(FxParser.IsEngineV2("\uFEFF{ \"engine\": 2 }"));
            Assert.False(FxParser.IsEngineV2(@"{ ""Type"": ""rain"", ""Color"": ""#FFFFFF"", ""ParticleSpeed"": 1.5 }"));   // mod antiguo
            Assert.False(FxParser.IsEngineV2(@"{ ""engine"": 1 }"));
            Assert.False(FxParser.IsEngineV2(@"{ ""engine"": ""2"" }"));
            Assert.False(FxParser.IsEngineV2(null));
            Assert.False(FxParser.IsEngineV2("   "));
            Assert.False(FxParser.IsEngineV2("[1,2]"));
            Assert.False(FxParser.IsEngineV2("{ roto"));

            Assert.True(Parse(FxSamples.Humo, out _).Behind);
            Assert.False(Parse(FxSamples.Tormenta, out _).Behind);
            Assert.False(Parse(@"{ ""engine"": 2, ""behind"": ""si"", ""layers"": [ { ""type"": ""particles"" } ] }", out _).Behind);
        }

        [Fact]
        public void Suggested_frame_rate_follows_the_effect()
        {
            Assert.Equal(0.0145, Parse(FxSamples.Tormenta, out _).SuggestedFrameSeconds, 4);   // lluvia + rayos: 60 fps
            Assert.Equal(0.028, Parse(FxSamples.Humo, out _).SuggestedFrameSeconds, 4);
            Assert.Equal(0.028, Parse(FxSamples.Confeti, out _).SuggestedFrameSeconds, 4);
            var dust = Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""speed"": [3, 10], ""wrap"": true } ] }", out _);
            Assert.Equal(0.046, dust.SuggestedFrameSeconds, 4);                                // deriva lenta: 20 fps
            var bolt = Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""bolt"" } ] }", out _);
            Assert.Equal(0.0145, bolt.SuggestedFrameSeconds, 4);
        }

        [Fact]
        public void Pulse_tail_and_allowColor_are_parsed_and_clamped()
        {
            var def = Parse(@"{ ""engine"": 2, ""allowColor"": true, ""layers"": [ { ""type"": ""particles"",
                ""pulse"": [3, 1], ""pulseDepth"": 9, ""tail"": true } ] }", out _);
            var p = (FxParticleLayer)def.Layers[0];
            Assert.True(def.AllowColor);
            Assert.True(p.Tail);
            Assert.Equal(1.0, p.Pulse.Min, 3);
            Assert.Equal(3.0, p.Pulse.Max, 3);
            Assert.Equal(1.0, p.PulseDepth, 3);

            var plain = Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"" } ] }", out _);
            Assert.False(plain.AllowColor);                                    // por defecto el color del panel NO aplasta el efecto
            Assert.False(((FxParticleLayer)plain.Layers[0]).Tail);
            Assert.Equal(0.0, ((FxParticleLayer)plain.Layers[0]).Pulse.Max, 3);
            Assert.False(Parse(FxSamples.Confeti, out _).AllowColor);          // el confeti conserva sus cinco colores
            Assert.True(Parse(FxSamples.Estrellas, out _).AllowColor);

            Assert.False(FxParser.TryParse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"", ""tail"": ""si"" } ] }", out _, out _, out _));
        }

        [Fact]
        public void Curtain_layer_is_parsed_with_defaults_and_clamps()
        {
            var def = Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""curtain"" },
                { ""type"": ""curtain"", ""count"": 99, ""baseY"": [2, -1], ""amplitude"": 1000, ""rays"": false,
                  ""colors"": [""#ff0000"", ""nada"", ""#00ff00""] } ] }", out _);
            var d = (FxCurtainLayer)def.Layers[0];
            Assert.Equal(4, d.Count);
            Assert.True(d.Rays);
            Assert.Equal(1, d.Colors.Count);

            var c = (FxCurtainLayer)def.Layers[1];
            Assert.Equal(FxParser.MaxCurtains, c.Count);
            Assert.Equal(0.1, c.BaseY.Min, 3);
            Assert.Equal(1.0, c.BaseY.Max, 3);
            Assert.Equal(80.0, c.Amplitude.Max, 3);
            Assert.False(c.Rays);
            Assert.Equal(2, c.Colors.Count);

            Assert.False(FxParser.TryParse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""curtain"", ""count"": ""cuatro"" } ] }", out _, out _, out _));
            Assert.Equal(0.046, Parse(FxSamples.Aurora, out _).SuggestedFrameSeconds, 4);   // casi inmóvil: 20 fps
        }

        [Fact]
        public void Classic_parity_properties_are_parsed_and_clamped()
        {
            var p = (FxParticleLayer)Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"",
                ""count"": 80, ""windInfluence"": 140, ""halo"": 99, ""haloAlpha"": 0.4, ""swing"": 40, ""sizeFrac"": [0.5, 0.2],
                ""aspect"": 99, ""life"": 9999, ""shape"": ""bubble"" } ] }", out _).Layers[0];
            Assert.Equal(80.0, p.Count, 3);
            Assert.Equal(140.0, p.WindInfluence, 3);
            Assert.Equal(12.0, p.Halo, 3);
            Assert.Equal(0.4, p.HaloAlpha, 3);
            Assert.Equal(40.0, p.Swing, 3);
            Assert.Equal(0.2, p.SizeFrac.Min, 3);
            Assert.Equal(0.5, p.SizeFrac.Max, 3);
            Assert.Equal(6.0, p.Aspect, 3);
            Assert.Equal(600.0, p.Life.Max, 3);
            Assert.Equal(FxShape.Bubble, p.Shape);

            var d = (FxParticleLayer)Parse(@"{ ""engine"": 2, ""layers"": [ { ""type"": ""particles"" } ] }", out _).Layers[0];
            Assert.Equal(0.0, d.Count, 3);                  // por defecto: modo «goteo» (rate)
            Assert.Equal(60.0, d.WindInfluence, 3);
            Assert.Equal(1.0, d.Aspect, 3);
            Assert.Equal(0.0, d.Halo, 3);
        }

        [Fact]
        public void Eleven_classics_are_valid_and_complete()
        {
            Assert.Equal(11, FxSamples.Classics.Count);
            Assert.Equal(11, FxSamples.Classics.Select(c => c.Id).Distinct().Count());
            foreach (var (id, json) in FxSamples.Classics)
            {
                var def = Parse(json, out int skipped);
                Assert.Equal(0, skipped);
                Assert.True(def.AllowColor, id + " debe aceptar el color del panel como los clásicos");
                Assert.False(string.IsNullOrWhiteSpace(def.Name), id);
            }
            Assert.True(Parse(FxSamples.Aurora, out _).Behind);   // la aurora es un fondo, como la clásica
        }

        [Fact]
        public void Accepts_bom_comments_and_trailing_commas()
        {
            var def = Parse("\uFEFF{ \"engine\": 2, // comentario\n \"layers\": [ { \"type\": \"particles\", }, ], }", out _);
            Assert.Equal(1, def.Layers.Count);
        }
    }
}
