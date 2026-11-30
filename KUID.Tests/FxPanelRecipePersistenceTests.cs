using System.Collections.Generic;
using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using Newtonsoft.Json;
using Xunit;

namespace KUID.Tests
{
    public class FxPanelRecipePersistenceTests
    {
        [Fact]
        public void Fence_recipe_id_round_trips_with_its_stable_fence_id()
        {
            var layout = new List<FenceData>
            {
                new() { Id = "fence-a", FxRecipeId = "ambient-glow" },
                new() { Id = "fence-b", FxRecipeId = "particles-blue" }
            };

            string json = JsonConvert.SerializeObject(layout);
            List<FenceData> loaded = JsonConvert.DeserializeObject<List<FenceData>>(json)!;

            Assert.Equal("fence-a", loaded[0].Id);
            Assert.Equal("ambient-glow", loaded[0].FxRecipeId);
            Assert.Equal("fence-b", loaded[1].Id);
            Assert.Equal("particles-blue", loaded[1].FxRecipeId);
        }

        [Fact]
        public void Older_layout_without_recipe_id_defaults_to_no_panel_fx()
        {
            List<FenceData> loaded = JsonConvert.DeserializeObject<List<FenceData>>(
                "[{\"Id\":\"legacy-fence\",\"Title\":\"Legacy\"}]")!;

            Assert.Single(loaded);
            Assert.Equal("legacy-fence", loaded[0].Id);
            Assert.Equal(string.Empty, loaded[0].FxRecipeId);
        }

        [Fact]
        public void Legacy_panel_recipe_id_migrates_to_independent_destination_settings()
        {
            List<FenceData> loaded = JsonConvert.DeserializeObject<List<FenceData>>(
                "[{\"Id\":\"legacy-fence\",\"FxRecipeId\":\"constelacion\"}]")!;

            LayoutValidator.SanitizeFences(loaded);

            FxEffectSettings migrated = Assert.IsType<FxEffectSettings>(loaded[0].FxConfiguration);
            Assert.Equal("constelacion", migrated.RecipeId);
            Assert.True(migrated.Enabled);
        }

        [Fact]
        public void Panel_settings_round_trip_and_disable_without_forgetting_customization()
        {
            var layout = new List<FenceData>
            {
                new()
                {
                    Id = "fence-a", FxRecipeId = "constelacion",
                    FxConfiguration = new FxEffectSettings
                    {
                        Enabled = false, RecipeId = "constelacion", Intensity = 1.7,
                        Speed = 0.8, Colors = new() { "#55AAFF" }
                    }
                },
                new() { Id = "fence-b", FxConfiguration = new FxEffectSettings { Enabled = false } }
            };

            List<FenceData> loaded = JsonConvert.DeserializeObject<List<FenceData>>(
                JsonConvert.SerializeObject(layout))!;

            FxEffectSettings configured = Assert.IsType<FxEffectSettings>(loaded[0].FxConfiguration);
            FxEffectSettings disabled = Assert.IsType<FxEffectSettings>(loaded[1].FxConfiguration);
            Assert.False(configured.Enabled);
            Assert.Equal("constelacion", configured.RecipeId);
            Assert.Equal(1.7, configured.Intensity);
            Assert.Equal(0.8, configured.Speed);
            Assert.Equal(new[] { "#55AAFF" }, configured.Colors);
            Assert.Empty(disabled.RecipeId);
        }
    }
}
