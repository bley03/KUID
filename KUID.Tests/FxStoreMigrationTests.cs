using System.Linq;
using KUID.Services;
using KUID.Services.Fx;
using Xunit;

namespace KUID.Tests
{
    public class FxStoreMigrationTests
    {
        [Fact]
        public void Every_store_effect_resolves_from_the_shared_fx_library_with_its_store_id()
        {
            foreach (StoreItem item in StoreCatalog.AllItems)
            {
                Assert.True(FxLibrary.TryGetBuiltin(item.Id, out FxRecipe recipe));
                Assert.Equal(item.Id, recipe.Id);
                Assert.Equal(item.Name, recipe.Name);
                Assert.NotEmpty(recipe.Layers);
                Assert.True(recipe.Layers.Count <= FxRecipe.MaxLayers);
            }
        }

        [Fact]
        public void Resolved_store_recipes_are_independent_copies()
        {
            const string id = "nieve_azul";
            Assert.True(FxLibrary.TryGetBuiltin(id, out FxRecipe first));
            Assert.True(FxLibrary.TryGetBuiltin(id, out FxRecipe second));
            first.Name = "changed locally";
            Assert.NotEqual(first.Name, second.Name);
            Assert.True(FxLibrary.TryGetBuiltin(id, out FxRecipe third));
            Assert.Equal(StoreCatalog.Find(id)!.Name, third.Name);
        }

        [Fact]
        public void Store_effects_with_different_identity_are_not_only_recolored_variants()
        {
            StoreItem matrixItem = StoreCatalog.Find("lluvia_matrix")!;
            StoreItem rainItem = StoreCatalog.Find("lluvia_carmesi")!;
            Assert.True(FxLegacyRecipeFactory.TryCreate(matrixItem, out FxRecipe matrix));
            Assert.True(FxLegacyRecipeFactory.TryCreate(rainItem, out FxRecipe rain));
            Assert.Equal(FxShape.Glyph, matrix.Layers[0].Shape);
            Assert.Equal(FxShape.Streak, rain.Layers[0].Shape);

            StoreItem pinkItem = StoreCatalog.Find("aurora_rosa")!;
            StoreItem violetItem = StoreCatalog.Find("aurora_violeta")!;
            Assert.True(FxLegacyRecipeFactory.TryCreate(pinkItem, out FxRecipe pink));
            Assert.True(FxLegacyRecipeFactory.TryCreate(violetItem, out FxRecipe violet));
            Assert.Equal(FxSurfaceKind.Aurora, pink.Surfaces[0].Kind);
            Assert.Equal(FxSurfaceKind.Aurora, violet.Surfaces[0].Kind);
            Assert.NotEqual(pink.Surfaces[0].Amplitude, violet.Surfaces[0].Amplitude);
            Assert.NotEqual(pink.Surfaces[0].Frequency, violet.Surfaces[0].Frequency);
        }

        [Fact]
        public void Sonar_ambient_rings_are_spawned_across_the_panel()
        {
            Assert.True(FxLibrary.TryGetBuiltin("sonar", out FxRecipe sonar));
            Assert.Contains(sonar.Layers, layer => layer.Shape == FxShape.Ring && layer.Region == FxRegion.Area);
            Assert.DoesNotContain(sonar.Layers, layer => layer.Shape == FxShape.Ring && layer.Region == FxRegion.Center);
        }

        [Fact]
        public void Aurora_color_variant_is_hidden_from_store_but_legacy_id_still_resolves()
        {
            Assert.DoesNotContain(StoreCatalog.AllItems, item => item.Id == "aurora_violeta");
            Assert.Contains(StoreCatalog.AllItems, item => item.Id == "aurora_rosa");
            Assert.NotNull(StoreCatalog.Find("aurora_violeta"));
            Assert.True(FxLibrary.TryGetBuiltin("aurora_violeta", out FxRecipe recipe));
            Assert.Equal("aurora_rosa", recipe.Id);
        }

        [Fact]
        public void New_visual_capabilities_round_trip_as_recipe_json()
        {
            var recipe = new FxRecipe
            {
                Id = "extended-json", Layers = { new FxLayer { Shape = FxShape.Flake, Curl = 42, SwayAmplitude = 12, GlowIntensity = 1.8 } },
                Surfaces = { new FxSurface { Kind = FxSurfaceKind.Aurora, Frequency = 0.4, Amplitude = 30, Segments = 24 } }
            };
            Assert.True(FxRecipe.TryParse(recipe.ToJson(), out FxRecipe parsed, out _));
            Assert.Equal(FxShape.Flake, parsed.Layers.Single().Shape);
            Assert.Equal(42, parsed.Layers.Single().Curl);
            Assert.Equal(FxSurfaceKind.Aurora, parsed.Surfaces.Single().Kind);
            Assert.Equal(24, parsed.Surfaces.Single().Segments);
        }
    }
}
