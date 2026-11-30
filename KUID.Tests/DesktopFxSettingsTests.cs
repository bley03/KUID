using System.Collections.Generic;
using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using Newtonsoft.Json;
using Xunit;

namespace KUID.Tests
{
    public class DesktopFxSettingsTests
    {
        [Fact]
        public void Older_global_settings_keep_Desktop_FX_disabled_by_default()
        {
            AppSettings settings = JsonConvert.DeserializeObject<AppSettings>("{}")!;

            Assert.False(settings.DesktopFxEnabled);
            Assert.Equal("constelacion", settings.DesktopFxRecipeId);
            Assert.Equal(1.0, settings.DesktopFxIntensity);
            Assert.Equal(1.0, settings.DesktopFxSpeed);
            Assert.Empty(settings.DesktopFxColors);
            Assert.Null(settings.DesktopFx); // old JSON is upgraded by the validator when loaded from disk
        }

        [Fact]
        public void Desktop_FX_global_settings_round_trip_without_changing_the_schema_shape()
        {
            var settings = new AppSettings
            {
                DesktopFx = new FxEffectSettings
                {
                    Enabled = true,
                    RecipeId = "polvo",
                    Intensity = 1.6,
                    Speed = 0.8,
                    Colors = new List<string> { "#2288CC", "#AA66FF" }
                }
            };
            LayoutValidator.SanitizeSettings(settings);

            AppSettings loaded = JsonConvert.DeserializeObject<AppSettings>(JsonConvert.SerializeObject(settings))!;

            Assert.True(loaded.DesktopFxEnabled);
            Assert.Equal("polvo", loaded.DesktopFxRecipeId);
            Assert.Equal(1.6, loaded.DesktopFxIntensity);
            Assert.Equal(0.8, loaded.DesktopFxSpeed);
            Assert.Equal(settings.DesktopFxColors, loaded.DesktopFxColors);
            Assert.True(loaded.DesktopFx!.Enabled);
            Assert.Equal("polvo", loaded.DesktopFx.RecipeId);
            Assert.Equal(settings.DesktopFx.Colors, loaded.DesktopFx.Colors);
        }

        [Fact]
        public void Desktop_FX_settings_are_bounded_and_palette_is_cleaned()
        {
            var settings = new AppSettings
            {
                DesktopFxEnabled = true,
                DesktopFxRecipeId = "bad recipe id",
                DesktopFxIntensity = 8,
                DesktopFxSpeed = 0.01,
                DesktopFxColors = new List<string> { "#2288CC", "bad-color", "#2288CC", "#AA66FF" }
            };

            Assert.True(LayoutValidator.SanitizeSettings(settings) >= 1);

            Assert.False(settings.DesktopFx!.Enabled);
            Assert.Equal(string.Empty, settings.DesktopFxRecipeId);
            Assert.Equal(4, settings.DesktopFxIntensity);
            Assert.Equal(0.1, settings.DesktopFxSpeed);
            Assert.Equal(new[] { "#2288CC", "#AA66FF" }, settings.DesktopFxColors);
        }

        [Fact]
        public void Previous_flat_desktop_fields_migrate_into_the_shared_configuration()
        {
            AppSettings settings = JsonConvert.DeserializeObject<AppSettings>(
                "{\"DesktopFxEnabled\":true,\"DesktopFxRecipeId\":\"polvo\",\"DesktopFxIntensity\":2,\"DesktopFxSpeed\":0.5,\"DesktopFxColors\":[\"#2288CC\"]}")!;

            LayoutValidator.SanitizeSettings(settings);

            Assert.True(settings.DesktopFx!.Enabled);
            Assert.Equal("polvo", settings.DesktopFx.RecipeId);
            Assert.Equal(2, settings.DesktopFx.Intensity);
            Assert.Equal(0.5, settings.DesktopFx.Speed);
            Assert.Equal(new[] { "#2288CC" }, settings.DesktopFx.Colors);
        }
    }
}
