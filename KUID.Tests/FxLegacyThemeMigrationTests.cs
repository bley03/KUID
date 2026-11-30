using System.Linq;
using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using Xunit;

namespace KUID.Tests
{
    public class FxLegacyThemeMigrationTests
    {
        [Theory]
        [InlineData("fx-rain", "lluvia_carmesi")]
        [InlineData("fx-snow", "nieve_azul")]
        [InlineData("fx-embers", "brasas_azules")]
        [InlineData("fx-starfield", "classic_stars")]
        [InlineData("fx-aurora", "aurora_rosa")]
        [InlineData("fx-fireflies", "luciernagas_doradas")]
        [InlineData("fx-bubbles", "burbujas_menta")]
        [InlineData("fx-meteors", "meteoros_cian")]
        [InlineData("fx-petals", "petalos_dorados")]
        [InlineData("fx-bokeh", "orbes_ambar")]
        [InlineData("fx-fog", "niebla_violeta")]
        [InlineData("tienda_aurora_rosa", "aurora_rosa")]
        [InlineData("tienda_aurora_violeta", "aurora_rosa")]
        [InlineData("fxr-tormenta", "tormenta")]
        [InlineData("pulse", "classic_pulse")]
        [InlineData("glow", "classic_glow")]
        [InlineData("electric", "classic_electric")]
        [InlineData("matrix", "classic_matrix")]
        [InlineData("fire", "classic_fire")]
        [InlineData("aurora", "classic_aurora")]
        [InlineData("rain", "classic_rain")]
        [InlineData("stars", "classic_stars")]
        public void Legacy_animation_themes_resolve_to_functional_library_recipes(string theme, string recipeId)
        {
            Assert.True(FxLegacyThemeMigration.TryGetRecipeId(theme, out string actual));
            Assert.Equal(recipeId, actual);
            Assert.True(FxLibrary.TryGetBuiltin(actual, out FxRecipe recipe));
            Assert.True(recipe.Layers.Count > 0 || recipe.Surfaces.Count > 0);
        }

        [Fact]
        public void Layout_migration_preserves_legacy_theme_and_custom_tuning()
        {
            var fence = new FenceData
            {
                AnimationTheme = "fx-rain", AnimationColor = "#3366FF", AnimationSpeed = 1.7,
                AnimationDensity = 2.2, AnimationBrightness = 1.4, AnimationSize = 1.3, AnimationWind = -0.4
            };
            LayoutValidator.SanitizeFence(fence);

            Assert.Equal("fx-rain", fence.AnimationTheme);
            Assert.Equal("lluvia_carmesi", fence.FxConfiguration!.RecipeId);
            Assert.True(fence.FxConfiguration.Enabled);
            Assert.Equal(2.2, fence.FxConfiguration.Intensity);
            Assert.Equal(1.7, fence.FxConfiguration.Speed);
            Assert.Equal(1.4, fence.FxConfiguration.Brightness);
            Assert.Equal(1.3, fence.FxConfiguration.Size);
            Assert.Equal(-0.4, fence.FxConfiguration.Wind);
            Assert.Equal(new[] { "#3366FF" }, fence.FxConfiguration.Colors);
        }

        [Fact]
        public void All_store_item_file_ids_map_to_the_same_shared_library_recipe()
        {
            foreach (StoreItem item in StoreCatalog.AllItems)
            {
                Assert.True(FxLegacyThemeMigration.TryGetRecipeId(StoreCatalog.FilePrefix + item.Id, out string recipeId));
                Assert.Equal(item.Id, recipeId);
                Assert.True(FxLibrary.TryGetBuiltin(recipeId, out _));
            }
        }

        [Fact]
        public void An_existing_explicitly_disabled_fx_configuration_is_not_overwritten_by_legacy_theme_migration()
        {
            var fence = new FenceData
            {
                AnimationTheme = "fx-rain",
                FxRecipeId = "classic_stars",
                FxConfiguration = new FxEffectSettings { Enabled = false, RecipeId = "classic_stars", Intensity = 1.8 }
            };

            LayoutValidator.SanitizeFence(fence);

            Assert.False(fence.FxConfiguration!.Enabled);
            Assert.Equal("classic_stars", fence.FxConfiguration.RecipeId);
            Assert.Equal(1.8, fence.FxConfiguration.Intensity);
        }

        [Fact]
        public void Migrated_recipe_variant_applies_legacy_size_brightness_wind_and_color()
        {
            Assert.True(FxLibrary.TryGetBuiltin("classic_fire", out FxRecipe definition));
            FxRecipe original = definition;
            var settings = new FxEffectSettings
            {
                Enabled = true, RecipeId = original.Id, Intensity = 1, Speed = 1,
                Brightness = 1.5, Size = 1.4, Wind = 0.5, Colors = { "#44AAFF" }
            };
            FxRecipe variant = settings.ApplyTo(original);

            Assert.Equal(0.5, variant.Wind);
            Assert.All(variant.Layers, layer => Assert.Equal("#44AAFF", layer.Colors.Single()));
            Assert.True(variant.Layers[0].SizeMax > original.Layers[0].SizeMax);
            Assert.True(variant.Layers[0].AlphaMax >= original.Layers[0].AlphaMax);
        }
    }
}
