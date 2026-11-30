using System.Collections.Generic;
using System.Linq;
using KUID.Models;
using KUID.Services.Fx;

namespace KUID.Services
{
    /// <summary>Copies active or saved animation choices to a newly created Fence without sharing mutable settings.</summary>
    public static class FenceEffectInheritance
    {
        public static void Apply(FenceData destination, IReadOnlyList<FenceData> existing)
        {
            if (destination == null || existing == null || existing.Count == 0) return;

            FenceData? borderSource = existing.LastOrDefault(item => item?.BorderFx is { Enabled: true });
            if (borderSource?.BorderFx != null) destination.BorderFx = borderSource.BorderFx.Copy();

            var candidates = existing
                .Select((data, index) => (Data: data, Index: index))
                .Where(item => item.Data != null && HasSavedEffects(item.Data))
                .ToList();
            if (candidates.Count == 0) return;

            // Prefer an effect currently enabled on a Fence; otherwise copy the most recent saved setup.
            var source = candidates.LastOrDefault(item => HasActiveEffects(item.Data));
            if (source.Data == null) source = candidates[^1];

            FenceData data = source.Data;
            destination.FxConfiguration = GetConfiguration(data).Copy();
            destination.FxRecipeId = destination.FxConfiguration.RecipeId;
            destination.AnimationTheme = data.AnimationTheme ?? "none";
            destination.AnimationColor = data.AnimationColor ?? string.Empty;
            destination.AnimationSpeed = data.AnimationSpeed;
            destination.AnimationDensity = data.AnimationDensity;
            destination.AnimationBrightness = data.AnimationBrightness;
            destination.AnimationLayerColors = data.AnimationLayerColors ?? string.Empty;
            destination.AnimationSize = data.AnimationSize;
            destination.AnimationWind = data.AnimationWind;
        }

        private static bool HasSavedEffects(FenceData data)
            => GetConfiguration(data).RecipeId.Length > 0 ||
               IsAnimationSelected(data.AnimationTheme);

        private static bool HasActiveEffects(FenceData data)
        {
            FxEffectSettings configuration = GetConfiguration(data);
            bool recipeActive = configuration.Enabled && configuration.RecipeId.Length > 0;
            bool legacyAnimationActive = IsAnimationSelected(data.AnimationTheme);
            return recipeActive || legacyAnimationActive;
        }

        private static bool IsAnimationSelected(string? theme)
            => !string.IsNullOrWhiteSpace(theme) && !string.Equals(theme.Trim(), "none", System.StringComparison.OrdinalIgnoreCase);

        private static FxEffectSettings GetConfiguration(FenceData data)
        {
            if (data.FxConfiguration != null && data.FxConfiguration.RecipeId.Length > 0) return data.FxConfiguration;
            if (data.FxConfiguration != null &&
                !FxLegacyThemeMigration.TryCreateSettings(data.AnimationTheme, data, out _))
                return data.FxConfiguration;
            string legacyId = data.FxRecipeId?.Trim() ?? string.Empty;
            if (legacyId.Length == 0 && FxLegacyThemeMigration.TryCreateSettings(data.AnimationTheme, data, out FxEffectSettings migrated))
                return migrated;
            return new FxEffectSettings
            {
                Enabled = legacyId.Length > 0,
                RecipeId = legacyId
            };
        }
    }
}
