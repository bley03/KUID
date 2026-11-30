using System;
using System.Collections.Generic;
using KUID.Models;
using KUID.Services;

namespace KUID.Services.Fx
{
    /// <summary>Maps persisted classic theme identifiers and tuning to a shared-library recipe configuration.</summary>
    public static class FxLegacyThemeMigration
    {
        private static readonly Dictionary<ParticleKind, string> ParticleRecipes = new()
        {
            [ParticleKind.Rain] = "lluvia_carmesi",
            [ParticleKind.Snow] = "nieve_azul",
            [ParticleKind.Embers] = "brasas_azules",
            [ParticleKind.Starfield] = "classic_stars",
            [ParticleKind.Aurora] = "aurora_rosa",
            [ParticleKind.Fireflies] = "luciernagas_doradas",
            [ParticleKind.Bubbles] = "burbujas_menta",
            [ParticleKind.Meteors] = "meteoros_cian",
            [ParticleKind.Petals] = "petalos_dorados",
            [ParticleKind.Bokeh] = "orbes_ambar",
            [ParticleKind.Fog] = "niebla_violeta"
        };

        public static bool TryGetRecipeId(string? theme, out string recipeId)
        {
            recipeId = string.Empty;
            if (string.IsNullOrWhiteSpace(theme)) return false;
            string key = theme.Trim();
            string recipeThemeId = FxLibrary.IdFromTheme(key);
            if (recipeThemeId.Length > 0 && FxLibrary.TryGetBuiltin(recipeThemeId, out _))
            {
                if (string.Equals(recipeThemeId, "aurora_violeta", StringComparison.Ordinal)) recipeThemeId = "aurora_rosa";
                recipeId = recipeThemeId;
                return true;
            }

            if (key.StartsWith(StoreCatalog.FilePrefix, StringComparison.Ordinal))
            {
                string storeId = key.Substring(StoreCatalog.FilePrefix.Length);
                if (string.Equals(storeId, "aurora_violeta", StringComparison.Ordinal)) storeId = "aurora_rosa";
                if (FxLibrary.TryGetBuiltin(storeId, out _)) { recipeId = storeId; return true; }
            }

            string normalized = key.ToLowerInvariant();
            string classicBuiltin = normalized switch
            {
                "pulse" => "classic_pulse", "glow" => "classic_glow", "electric" => "classic_electric",
                "matrix" => "classic_matrix", "fire" => "classic_fire", "aurora" => "classic_aurora",
                "rain" => "classic_rain", "stars" => "classic_stars", _ => string.Empty
            };
            if (classicBuiltin.Length > 0 && FxLibrary.TryGetBuiltin(classicBuiltin, out _))
            {
                recipeId = classicBuiltin;
                return true;
            }

            if (AnimationThemes.TryGetKind(normalized, out ParticleKind kind) && ParticleRecipes.TryGetValue(kind, out string? id)
                && FxLibrary.TryGetBuiltin(id, out _))
            {
                recipeId = id;
                return true;
            }
            return false;
        }

        public static bool TryCreateSettings(string? theme, FenceData data, out FxEffectSettings settings)
        {
            settings = new FxEffectSettings();
            if (!TryGetRecipeId(theme, out string recipeId)) return false;
            var colors = new List<string>();
            string layers = AnimationThemes.NormalizeColorList(data.AnimationLayerColors);
            if (layers.Length > 0) colors.AddRange(layers.Split(',', StringSplitOptions.RemoveEmptyEntries));
            else
            {
                string color = AnimationThemes.NormalizeColor(data.AnimationColor);
                if (color.Length > 0) colors.Add(color);
            }

            settings = new FxEffectSettings
            {
                Enabled = true,
                RecipeId = recipeId,
                Intensity = AnimationThemes.ClampDensity(data.AnimationDensity),
                Speed = AnimationThemes.ClampSpeed(data.AnimationSpeed),
                Brightness = AnimationThemes.ClampBrightness(data.AnimationBrightness),
                Size = AnimationThemes.ClampSize(data.AnimationSize),
                Wind = AnimationThemes.ClampWind(data.AnimationWind),
                Colors = colors
            };
            settings.Sanitize();
            return true;
        }
    }
}
