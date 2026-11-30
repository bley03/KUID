using System;
using System.Linq;
using KUID.Services;
using KUID.Services.Fx;
using Xunit;

namespace KUID.Tests
{
    /// <summary>Tienda v2: categorías, y las capacidades nuevas del motor (muerte, suelo, latido, apogeo, chispas, clic).</summary>
    public class StoreV2Tests
    {
        [Fact]
        public void The_store_has_seventeen_effects_and_each_one_has_a_category()
        {
            Assert.Equal(17, StoreCatalog.AllItems.Count);
            foreach (StoreItem item in StoreCatalog.AllItems)
                Assert.Contains(StoreCatalog.CategoryOf(item), StoreCatalog.Categories);
            Assert.All(StoreCatalog.Categories.Where(c => c != StoreCatalog.CategoryInteractive),
                category => Assert.Contains(StoreCatalog.AllItems, i => StoreCatalog.CategoryOf(i) == category));
            Assert.Contains(StoreCatalog.AllItems, i => StoreCatalog.MatchesCategory(i, StoreCatalog.CategoryInteractive));
        }

        [Fact]
        public void Every_store_effect_runs_and_stays_inside_its_particle_budget()
        {
            foreach (StoreItem item in StoreCatalog.AllItems)
            {
                Assert.True(FxLibrary.TryGetBuiltin(item.Id, out FxRecipe recipe), item.Id);
                var sim = new FxSimulation(recipe, 5);
                sim.Resize(320, 220);
                for (int i = 0; i < 600; i++) sim.Step(1 / 60.0);
                Assert.True(sim.Count > 0, item.Id);
                Assert.True(sim.Count <= FxRecipe.MaxPerLayer * FxRecipe.MaxLayers, item.Id);
            }
        }

        [Fact]
        public void Fireworks_rockets_explode_into_sparks_inside_the_panel()
        {
            Assert.True(FxStoreRecipes.TryGet("fuegos_artificiales", out FxRecipe recipe));
            var sim = new FxSimulation(recipe, 3);
            sim.Resize(320, 220);
            int peak = 0;
            for (int i = 0; i < 600; i++) { sim.Step(1 / 60.0); peak = Math.Max(peak, sim.Layers[1].N); }
            Assert.True(peak >= 40);
        }

        [Fact]
        public void Heartbeat_emits_two_beats_per_period_and_click_speeds_it_up()
        {
            Assert.True(FxStoreRecipes.TryGet("latido", out FxRecipe recipe));
            int Births(bool click)
            {
                var sim = new FxSimulation(recipe, 3);
                sim.Resize(320, 220);
                if (click) sim.SetPointer(50, 50, true, pressed: true);
                int births = 0, previous = sim.Layers[0].N;
                for (int i = 0; i < 60 * 3; i++)
                {
                    sim.Step(1 / 60.0);
                    int now = sim.Layers[0].N;
                    if (now > previous) births += now - previous;
                    previous = now;
                }
                return births;
            }
            int calm = Births(false);
            Assert.InRange(calm, 5, 7);                 // 3 s × 2 latidos
            Assert.True(Births(true) > calm);            // el corazón se acelera
        }

        [Fact]
        public void Storm_rain_splashes_at_the_floor_and_a_click_records_a_bolt_position()
        {
            Assert.True(FxStoreRecipes.TryGet("tormenta", out FxRecipe recipe));
            var sim = new FxSimulation(recipe, 3);
            sim.Resize(320, 220);
            int splashes = 0;
            for (int i = 0; i < 240; i++) { sim.Step(1 / 60.0); splashes = Math.Max(splashes, sim.Layers[3].N); }
            Assert.True(splashes > 5);

            sim.SetPointer(120, 90, true, pressed: true);
            Assert.Equal(1, sim.ClickCount);
            Assert.Equal(120, sim.ClickX);
            Assert.Equal(90, sim.ClickY);
        }

        [Fact]
        public void Bubbles_pop_when_clicked_and_leave_droplets()
        {
            Assert.True(FxLibrary.TryGetBuiltin("burbujas_menta", out FxRecipe recipe));
            var sim = new FxSimulation(recipe, 9);
            sim.Resize(320, 220);
            for (int i = 0; i < 300; i++) sim.Step(1 / 60.0);
            var bubble = sim.Layers[0].Particles.ToArray().First();
            int before = sim.Layers[0].N;
            sim.BurstAt(bubble.X, bubble.Y);
            Assert.True(sim.Layers[0].N < before);
            Assert.True(sim.Layers[4].N > 0);
        }

        [Fact]
        public void New_layer_capabilities_round_trip_and_are_clamped()
        {
            var recipe = new FxRecipe
            {
                Id = "v2", Layers = { new FxLayer { Shape = FxShape.Blob, DeathLayer = 99, DeathCount = 999, BeatPeriod = 1.1, TailLength = 99, KillAtFloor = true, ApexMax = 5 } },
                Surfaces = { new FxSurface { Kind = FxSurfaceKind.Lightning, ClickBolt = true } }
            };
            recipe.Sanitize();
            Assert.True(FxRecipe.TryParse(recipe.ToJson(), out FxRecipe parsed, out _));
            FxLayer layer = parsed.Layers.Single();
            Assert.Equal(FxShape.Blob, layer.Shape);
            Assert.True(layer.DeathLayer <= FxRecipe.MaxLayers - 1);
            Assert.True(layer.DeathCount <= 60);
            Assert.True(layer.TailLength <= 24);
            Assert.True(layer.ApexMax <= 1);
            Assert.True(layer.KillAtFloor);
            Assert.True(parsed.Surfaces.Single().ClickBolt);
        }
    }
}
