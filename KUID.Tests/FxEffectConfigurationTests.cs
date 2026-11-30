using System.Collections.Generic;
using KUID.Services.Fx;
using Xunit;

namespace KUID.Tests
{
    public class FxEffectConfigurationTests
    {
        [Fact]
        public void Different_destinations_can_customize_the_same_definition_independently()
        {
            var definition = new FxRecipe
            {
                Id = "shared",
                Colors = { "#FFFFFF" },
                Layers = { new FxLayer { Rate = 20, Max = 20, SpeedMin = 10, SpeedMax = 20 } },
                Surfaces = { new FxSurface { Speed = 1, Color = "#FFFFFF" } }
            }.Sanitize();
            string originalJson = definition.ToJson();

            FxRecipe panel = new FxEffectSettings
            {
                Enabled = true, RecipeId = "shared", Intensity = 2, Speed = 0.5,
                Colors = new List<string> { "#FF0000" }
            }.ApplyTo(definition);
            FxRecipe desktop = new FxEffectSettings
            {
                Enabled = true, RecipeId = "shared", Intensity = 0.5, Speed = 2,
                Colors = new List<string> { "#0000FF" }
            }.ApplyTo(definition);

            Assert.Equal(20, definition.Layers[0].Rate);
            Assert.Equal(20, definition.Layers[0].Max);
            Assert.Equal(40, panel.Layers[0].Rate);
            Assert.Equal(40, panel.Layers[0].Max);
            Assert.Equal(10, desktop.Layers[0].Rate);
            Assert.Equal(10, desktop.Layers[0].Max);
            Assert.Equal("#FF0000", panel.Colors[0]);
            Assert.Equal("#0000FF", desktop.Colors[0]);
            Assert.Equal(0.5, panel.Surfaces[0].Speed);
            Assert.Equal(2, desktop.Surfaces[0].Speed);
            Assert.Equal(originalJson, definition.ToJson());
        }

        [Fact]
        public void Settings_sanitization_clamps_multipliers_and_normalizes_palette()
        {
            var settings = new FxEffectSettings
            {
                Enabled = true,
                RecipeId = " bad id ",
                Intensity = double.NaN,
                Speed = 99,
                Colors = new List<string> { "bad!", "#2288CC", "#2288CC" }
            };

            int repairs = settings.Sanitize();

            Assert.True(repairs >= 4);
            Assert.False(settings.Enabled);
            Assert.Equal(string.Empty, settings.RecipeId);
            Assert.Equal(1, settings.Intensity);
            Assert.Equal(4, settings.Speed);
            Assert.Equal(new[] { "#2288CC" }, settings.Colors);
        }

        [Fact]
        public void Disabling_preserves_the_selected_recipe_and_customization()
        {
            var settings = new FxEffectSettings
            {
                Enabled = false, RecipeId = "constelacion", Intensity = 1.8,
                Speed = 0.7, Colors = new List<string> { "#33AAFF" }
            };

            FxEffectSettings restored = settings.Copy();

            Assert.False(restored.Enabled);
            Assert.Equal("constelacion", restored.RecipeId);
            Assert.Equal(1.8, restored.Intensity);
            Assert.Equal(0.7, restored.Speed);
            Assert.Equal(new[] { "#33AAFF" }, restored.Colors);
        }
    }
}
