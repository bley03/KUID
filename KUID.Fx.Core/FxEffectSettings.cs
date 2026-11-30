using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KUID.Services.Fx
{
    /// <summary>
    /// Per-destination choice and customization of a reusable recipe. This is configuration data,
    /// not a recipe definition and not a Runtime instance.
    /// </summary>
    public sealed class FxEffectSettings
    {
        public bool Enabled { get; set; }
        public string RecipeId { get; set; } = string.Empty;
        public double Intensity { get; set; } = 1.0;
        public double Speed { get; set; } = 1.0;
        public double Brightness { get; set; } = 1.0;
        public double Size { get; set; } = 1.0;
        public double Wind { get; set; }
        public List<string> Colors { get; set; } = new();

        /// <summary>Repairs values from persistence and returns the number of fields repaired.</summary>
        public int Sanitize()
        {
            int repairs = 0;
            string id = RecipeId?.Trim() ?? string.Empty;
            if (id.Length > 64 || id.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-')))
                id = string.Empty;
            if (id != RecipeId) { RecipeId = id; repairs++; }

            double intensity = double.IsFinite(Intensity) ? Math.Clamp(Intensity, 0, 4) : 1.0;
            if (intensity != Intensity) { Intensity = intensity; repairs++; }
            double speed = double.IsFinite(Speed) ? Math.Clamp(Speed, 0.1, 4) : 1.0;
            if (speed != Speed) { Speed = speed; repairs++; }
            double brightness = double.IsFinite(Brightness) ? Math.Clamp(Brightness, 0.2, 2.0) : 1.0;
            if (brightness != Brightness) { Brightness = brightness; repairs++; }
            double size = double.IsFinite(Size) ? Math.Clamp(Size, 0.5, 2.5) : 1.0;
            if (size != Size) { Size = size; repairs++; }
            double wind = double.IsFinite(Wind) ? Math.Clamp(Wind, -1.0, 1.0) : 0.0;
            if (wind != Wind) { Wind = wind; repairs++; }

            if (Colors == null) { Colors = new(); repairs++; }
            else
            {
                var clean = new List<string>(Math.Min(Colors.Count, 8));
                foreach (string? value in Colors)
                {
                    string color = FxValueRules.NormalizeColor(value);
                    if (color.Length > 0 && !clean.Contains(color, StringComparer.OrdinalIgnoreCase) && clean.Count < 8)
                        clean.Add(color);
                }
                if (!Colors.SequenceEqual(clean, StringComparer.OrdinalIgnoreCase))
                {
                    Colors = clean;
                    repairs++;
                }
            }

            if (Enabled && RecipeId.Length == 0) { Enabled = false; repairs++; }
            return repairs;
        }

        public FxEffectSettings Copy() => new()
        {
            Enabled = Enabled,
            RecipeId = RecipeId ?? string.Empty,
            Intensity = Intensity,
            Speed = Speed,
            Brightness = Brightness,
            Size = Size,
            Wind = Wind,
            Colors = Colors == null ? new() : new List<string>(Colors)
        };

        /// <summary>Builds a sanitized, independently owned variant without changing the shared definition.</summary>
        public FxRecipe ApplyTo(FxRecipe definition)
        {
            ArgumentNullException.ThrowIfNull(definition);
            if (!FxRecipe.TryParse(definition.ToJson(), out FxRecipe variant, out string error))
                throw new ArgumentException("La receta base no es válida: " + error, nameof(definition));

            FxEffectSettings settings = Copy();
            settings.Sanitize();
            foreach (FxLayer layer in variant.Layers)
            {
                layer.Rate *= settings.Intensity;
                layer.Max = (int)Math.Round(layer.Max * settings.Intensity, MidpointRounding.AwayFromZero);
                layer.SpeedMin *= settings.Speed;
                layer.SpeedMax *= settings.Speed;
                layer.SizeMin *= settings.Size;
                layer.SizeMax *= settings.Size;
                layer.AlphaMin = Math.Clamp(layer.AlphaMin * settings.Brightness, 0, 1);
                layer.AlphaMax = Math.Clamp(layer.AlphaMax * settings.Brightness, layer.AlphaMin, 1);
            }
            foreach (FxSurface surface in variant.Surfaces)
            {
                surface.Speed *= settings.Speed;
                surface.Alpha = Math.Clamp(surface.Alpha * settings.Brightness, 0.02, 1);
            }
            variant.Wind = settings.Wind;

            if (settings.Colors.Count > 0)
            {
                variant.Colors = new(settings.Colors);
                foreach (FxLayer layer in variant.Layers)
                    layer.Colors = new(settings.Colors);
                foreach (FxSurface surface in variant.Surfaces)
                    surface.Color = settings.Colors[0];
            }

            return variant.Sanitize();
        }

        /// <summary>Stable key used to detect whether a destination needs a new simulation instance.</summary>
        public string ConfigurationKey()
        {
            FxEffectSettings clean = Copy();
            clean.Sanitize();
            return string.Join("|", clean.Enabled, clean.RecipeId,
                clean.Intensity.ToString("R", CultureInfo.InvariantCulture),
                clean.Speed.ToString("R", CultureInfo.InvariantCulture),
                clean.Brightness.ToString("R", CultureInfo.InvariantCulture),
                clean.Size.ToString("R", CultureInfo.InvariantCulture),
                clean.Wind.ToString("R", CultureInfo.InvariantCulture),
                string.Join(",", clean.Colors));
        }
    }
}
