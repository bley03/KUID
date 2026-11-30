using System;
using System.Collections.Generic;

namespace KUID.Services.Fx
{
    /// <summary>Pure value normalization shared by the FX simulation and legacy animation settings.</summary>
    internal static class FxValueRules
    {
        public const double MinSpeed = 0.1, MaxSpeed = 4.0;
        public const double MinDensity = 0.0, MaxDensity = 3.0;
        public const double MinBrightness = 0.2, MaxBrightness = 2.0;
        public const double MinSize = 0.5, MaxSize = 2.5;
        public const double MinWind = -1.0, MaxWind = 1.0;

        public static double ClampSpeed(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ? 1.0 : Math.Clamp(value, MinSpeed, MaxSpeed);

        public static double ClampDensity(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ? 1.0 : Math.Clamp(value, MinDensity, MaxDensity);

        public static double ClampBrightness(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ? 1.0 : Math.Clamp(value, MinBrightness, MaxBrightness);

        public static double ClampSize(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ? 1.0 : Math.Clamp(value, MinSize, MaxSize);

        public static double ClampWind(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ? 0.0 : Math.Clamp(value, MinWind, MaxWind);

        /// <summary>Normalizes a comma/semicolon/space-separated palette; invalid entries are discarded.</summary>
        public static string NormalizeColorList(string? list)
        {
            if (string.IsNullOrWhiteSpace(list)) return string.Empty;
            var normalized = new List<string>();
            foreach (string part in list.Split(',', ';', ' '))
            {
                string color = NormalizeColor(part);
                if (color.Length > 0 && normalized.Count < 5) normalized.Add(color);
            }
            return string.Join(",", normalized);
        }

        /// <summary>Normalizes RGB hex colors; empty/invalid values remain empty.</summary>
        public static string NormalizeColor(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return string.Empty;
            string value = hex.Trim();
            if (value.StartsWith("#", StringComparison.Ordinal)) value = value.Substring(1);
            if (value.Length == 3)
                value = string.Concat(value[0], value[0], value[1], value[1], value[2], value[2]);
            if (value.Length != 6) return string.Empty;
            foreach (char character in value)
                if (!Uri.IsHexDigit(character)) return string.Empty;
            return "#" + value.ToUpperInvariant();
        }
    }
}
