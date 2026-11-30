using System.Linq;
using KUID.Services;
using KUID.Services.Fx;
using Newtonsoft.Json.Linq;
using Xunit;

namespace KUID.Tests
{
    public class FxEngineTests
    {
        [Fact]
        public void Every_builtin_recipe_is_valid_and_roundtrips()
        {
            Assert.NotEmpty(FxLibrary.Entries);
            foreach (var e in FxLibrary.Entries)
            {
                Assert.True(FxLibrary.TryGetBuiltin(e.Id, out var r), e.Id);
                Assert.True(FxRecipe.TryParse(r.ToJson(), out _, out string err), e.Id + ": " + err);
                Assert.True(FxLibrary.TryResolve(FxLibrary.ThemeIdFor(e.Id), null, out _), e.Id);
            }
        }

        [Fact]
        public void Builtin_ids_are_unique_and_safe()
        {
            Assert.Equal(FxLibrary.Entries.Count, FxLibrary.Entries.Select(e => e.Id).Distinct().Count());
            Assert.All(FxLibrary.Entries, e => Assert.True(FxLibrary.IsSafeId(e.Id), e.Id));
        }

        [Fact]
        public void Simulation_fills_stays_bounded_and_never_produces_nan()
        {
            foreach (var e in FxLibrary.Entries)
            {
                FxLibrary.TryGetBuiltin(e.Id, out var r);
                var sim = new FxSimulation(r, seed: 7);
                sim.Resize(400, 300);
                sim.SetPointer(200, 150, true);
                for (int i = 0; i < 600; i++) sim.Step(1 / 60.0);
                sim.BurstAt(100, 100);
                for (int i = 0; i < 120; i++) sim.Step(1 / 60.0);

                Assert.True(sim.Count <= FxRecipe.MaxTotal + FxRecipe.MaxLayers * 40, e.Id);
                foreach (var ls in sim.Layers)
                    foreach (var p in ls.Particles)
                    {
                        Assert.False(double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.X) || double.IsInfinity(p.Y), e.Id);
                    }
            }
        }

        [Fact]
        public void Same_seed_gives_same_simulation()
        {
            FxLibrary.TryGetBuiltin("enjambre", out var r);
            var a = new FxSimulation(r, 5); var b = new FxSimulation(r, 5);
            a.Resize(300, 200); b.Resize(300, 200);
            for (int i = 0; i < 100; i++) { a.Step(0.016); b.Step(0.016); }
            Assert.Equal(SimulationSnapshot(a), SimulationSnapshot(b));
        }

        [Fact]
        public void Recipe_json_contract_preserves_string_enums_and_sanitized_values()
        {
            var recipe = new FxRecipe
            {
                Id = "compatibility",
                Name = "Compatibility",
                Colors = { "#abc" },
                Layers =
                {
                    new FxLayer
                    {
                        Shape = FxShape.Ring,
                        Region = FxRegion.Center,
                        AlphaCurve = FxAlphaCurve.FadeOut,
                        Max = 17,
                        Rate = 2.5
                    }
                },
                Surfaces = { new FxSurface { Kind = FxSurfaceKind.Breath, Color = "#123456" } }
            };
            recipe.Sanitize();

            string json = recipe.ToJson();
            JObject token = JObject.Parse(json);
            Assert.Equal("Ring", token["Layers"]![0]!["Shape"]!.Value<string>());
            Assert.Equal("Center", token["Layers"]![0]!["Region"]!.Value<string>());
            Assert.Equal("Breath", token["Surfaces"]![0]!["Kind"]!.Value<string>());
            Assert.Equal("#AABBCC", token["Colors"]![0]!.Value<string>());

            Assert.True(FxRecipe.TryParse(json, out var parsed, out string error), error);
            Assert.Equal(json, parsed.ToJson());
        }

        [Fact]
        public void Click_burst_launches_particles_only_on_the_press_edge()
        {
            Assert.True(FxStoreRecipes.TryGet("fuegos_artificiales", out var r));
            var sim = new FxSimulation(r, 1);
            sim.Resize(300, 200);
            int before = sim.Count;
            sim.SetPointer(50, 50, true, pressed: true);
            int after = sim.Count;
            Assert.True(after - before >= 40);
            sim.SetPointer(51, 50, true, pressed: true);   // mantener pulsado no repite la ráfaga
            Assert.Equal(after, sim.Count);
        }

        [Fact]
        public void Density_zero_removes_particles()
        {
            FxLibrary.TryGetBuiltin("constelacion", out var r);
            var sim = new FxSimulation(r, 3);
            sim.Resize(300, 200);
            for (int i = 0; i < 100; i++) sim.Step(0.05);
            Assert.True(sim.Count > 0);
            sim.Density = 0;
            Assert.Equal(0, sim.Count);
        }

        [Fact]
        public void Hostile_json_is_clamped_or_rejected()
        {
            Assert.True(FxRecipe.TryParse("{\"Layers\":[{\"Max\":999999,\"Rate\":1e12,\"SizeMax\":1e9,\"Sides\":-4,\"Glyphs\":\"\"}]}", out var h, out _));
            var l = h.Layers[0];
            Assert.True(l.Max <= FxRecipe.MaxPerLayer);
            Assert.True(l.Rate <= 400);
            Assert.True(l.Sides >= 3);
            Assert.NotEmpty(l.Glyphs);

            Assert.False(FxRecipe.TryParse("{no es json", out _, out _));
            Assert.False(FxRecipe.TryParse("{}", out _, out _));
            Assert.False(FxRecipe.TryParse(null, out _, out _));
        }

        [Fact]
        public void Classic_mods_are_not_mistaken_for_recipes()
        {
            Assert.False(FxRecipe.LooksLikeRecipe("{\"Type\":\"rain\",\"Color\":\"#FFFFFF\"}"));
            Assert.False(FxRecipe.LooksLikeRecipe("no es json"));
            Assert.True(FxRecipe.LooksLikeRecipe("{\"Layers\":[]}"));
        }

        [Fact]
        public void Store_recipe_items_install_a_recipe_file()
        {
            Assert.NotEmpty(StoreCatalog.RecipeItems);
            foreach (var item in StoreCatalog.RecipeItems)
            {
                Assert.True(item.IsRecipe && item.IsFree, item.Id);
                Assert.True(StoreCatalog.IsValidId(item.Id), item.Id);
                Assert.True(FxRecipe.LooksLikeRecipe(item.ModJson), item.Id);
                Assert.True(FxRecipe.TryParse(item.ModJson, out _, out string err), item.Id + ": " + err);
            }
            Assert.Equal(StoreCatalog.AllItems.Count, StoreCatalog.AllItems.Select(i => i.Id).Distinct().Count());
            Assert.NotNull(StoreCatalog.Find("tormenta"));
        }

        private static object[] SimulationSnapshot(FxSimulation simulation) =>
            simulation.Layers
                .SelectMany(layer => layer.Particles.ToArray())
                .Select(p => (object)(p.X, p.Y, p.VX, p.VY, p.Age, p.Life, p.Size, p.Alpha,
                    p.Phase, p.Rot, p.Spin, p.Color, p.GlyphSeed, p.TrailN,
                    Trail: p.Trail == null ? string.Empty : string.Join(",", p.Trail)))
                .ToArray();
    }
}
