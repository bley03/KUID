using System.Linq;
using KUID.Services.Fx;
using Xunit;

namespace KUID.Tests
{
    public class FxBorderRecipesTests
    {
        [Fact]
        public void Every_border_style_builds_a_valid_recipe_within_limits()
        {
            foreach (var style in FxBorderSettings.Styles)
            {
                var settings = new FxBorderSettings { Enabled = true, Style = style.Id, Intensity = 2.5, Speed = 3, Width = 3 };
                FxRecipe recipe = FxBorderRecipes.Build(settings, "#5B9CF6", 1200, 600);
                Assert.True(recipe.Layers.Count > 0 || recipe.Surfaces.Count > 0, style.Id);
                Assert.True(recipe.Layers.Count <= FxRecipe.MaxLayers);
                Assert.True(recipe.Surfaces.Count <= FxRecipe.MaxSurfaces);
                Assert.True(recipe.Layers.Sum(l => l.Max) <= FxRecipe.MaxTotal);
            }
        }

        [Fact]
        public void Particle_count_adapts_to_panel_size()
        {
            var settings = new FxBorderSettings { Enabled = true, Style = FxBorderSettings.StyleParticles };
            int small = FxBorderRecipes.Build(settings, "#FFFFFF", 200, 120).Layers.Sum(l => l.Max);
            int large = FxBorderRecipes.Build(settings, "#FFFFFF", 1600, 700).Layers.Sum(l => l.Max);
            Assert.True(large > small);
        }

        [Fact]
        public void Auto_color_follows_the_panel_border_and_a_chosen_color_wins()
        {
            var auto = new FxBorderSettings { Enabled = true };
            Assert.Equal("#FF8800", FxBorderRecipes.EffectiveColor(auto, "#ff8800"));
            Assert.Equal(FxBorderRecipes.FallbackColor, FxBorderRecipes.EffectiveColor(auto, "no-es-color"));
            var chosen = new FxBorderSettings { Enabled = true, Color = "#00ffcc" };
            Assert.Equal("#00FFCC", FxBorderRecipes.EffectiveColor(chosen, "#ff8800"));
        }

        [Fact]
        public void Invalid_values_are_repaired_and_configuration_key_tracks_changes()
        {
            var settings = new FxBorderSettings { Style = "inexistente", Color = "xyz", Intensity = double.NaN, Speed = 99, Width = -4 };
            Assert.True(settings.Sanitize() > 0);
            Assert.Equal(FxBorderSettings.StyleComet, settings.Style);
            Assert.Equal(string.Empty, settings.Color);
            Assert.Equal(1.0, settings.Intensity);
            Assert.Equal(3.0, settings.Speed);
            Assert.Equal(0.5, settings.Width);
            Assert.NotEqual(settings.ConfigurationKey("#112233", 3), settings.ConfigurationKey("#112233", 4));
            Assert.NotEqual(settings.ConfigurationKey("#112233", 3), settings.ConfigurationKey("#445566", 3));
        }

        [Fact]
        public void Border_is_not_part_of_the_theme_recipes()
        {
            foreach (string id in new[] { "nieve_azul", "brasas_azules", "luciernagas_doradas", "burbujas_menta", "orbes_ambar", "niebla_violeta" })
            {
                Assert.True(FxLibrary.TryGetBuiltin(id, out FxRecipe recipe), id);
                Assert.DoesNotContain(recipe.Surfaces, surface => surface.Kind == FxSurfaceKind.Breath);
            }
        }
    }
}
