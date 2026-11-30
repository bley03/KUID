using System.Collections.Generic;
using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using Xunit;

namespace KUID.Tests
{
    public class FenceEffectInheritanceTests
    {
        [Fact]
        public void New_fence_inherits_the_most_recent_active_fx_setup_as_an_independent_copy()
        {
            var first = new FenceData
            {
                FxConfiguration = new FxEffectSettings
                {
                    Enabled = true, RecipeId = "constelacion", Intensity = 1.8,
                    Speed = 0.7, Colors = new List<string> { "#55AAFF" }
                }
            };
            var laterButDisabled = new FenceData
            {
                FxConfiguration = new FxEffectSettings
                {
                    Enabled = false, RecipeId = "polvo", Intensity = 2,
                    Colors = new List<string> { "#FFAA44" }
                }
            };
            var created = new FenceData();

            FenceEffectInheritance.Apply(created, new[] { first, laterButDisabled });

            Assert.True(created.FxConfiguration!.Enabled);
            Assert.Equal("constelacion", created.FxRecipeId);
            Assert.Equal(1.8, created.FxConfiguration.Intensity);
            Assert.Equal(0.7, created.FxConfiguration.Speed);
            Assert.Equal(new[] { "#55AAFF" }, created.FxConfiguration.Colors);
            created.FxConfiguration.Colors[0] = "#FFFFFF";
            Assert.Equal("#55AAFF", first.FxConfiguration.Colors[0]);
        }

        [Fact]
        public void When_no_effect_is_active_the_new_fence_keeps_the_most_recent_saved_setup()
        {
            var existing = new List<FenceData>
            {
                new() { FxConfiguration = new FxEffectSettings { Enabled = false, RecipeId = "constelacion", Intensity = 1.5 } },
                new() { FxConfiguration = new FxEffectSettings { Enabled = false, RecipeId = "polvo", Speed = 2 } }
            };
            var created = new FenceData();

            FenceEffectInheritance.Apply(created, existing);

            Assert.False(created.FxConfiguration!.Enabled);
            Assert.Equal("polvo", created.FxConfiguration.RecipeId);
            Assert.Equal(2, created.FxConfiguration.Speed);
        }

        [Fact]
        public void Legacy_active_animation_is_inherited_with_its_individual_controls()
        {
            var oldFence = new FenceData
            {
                AnimationTheme = "rain",
                AnimationColor = "#3366FF",
                AnimationSpeed = 1.7,
                AnimationDensity = 2.2,
                AnimationBrightness = 1.4,
                AnimationSize = 1.3,
                AnimationWind = -0.4
            };
            var created = new FenceData();

            FenceEffectInheritance.Apply(created, new[] { oldFence });

            Assert.Equal("rain", created.AnimationTheme);
            Assert.Equal("#3366FF", created.AnimationColor);
            Assert.Equal(1.7, created.AnimationSpeed);
            Assert.Equal(2.2, created.AnimationDensity);
            Assert.Equal(1.4, created.AnimationBrightness);
            Assert.Equal(1.3, created.AnimationSize);
            Assert.Equal(-0.4, created.AnimationWind);
            Assert.True(created.FxConfiguration!.Enabled);
            Assert.Equal("classic_rain", created.FxConfiguration.RecipeId);
            Assert.Equal(1.7, created.FxConfiguration.Speed);
            Assert.Equal(2.2, created.FxConfiguration.Intensity);
            Assert.Equal(1.4, created.FxConfiguration.Brightness);
            Assert.Equal(1.3, created.FxConfiguration.Size);
            Assert.Equal(-0.4, created.FxConfiguration.Wind);
        }
    }
}
