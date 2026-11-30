using System;

namespace KUID.Services
{
    /// <summary>Normalización y límites del aspecto de un panel (alineaciones, etiquetas, borde y barra de título). LÓGICA PURA.</summary>
    public static class FenceLook
    {
        public const double MinBorder = 0,  MaxBorder = 6;
        public const double MinRadius = 0,  MaxRadius = 28;
        public const double MinTitleSize = 9, MaxTitleSize = 24;
        public const double DefaultTitleSize = 11.5;

        public static string NormH(string? v) => v?.Trim().ToLowerInvariant() switch
        { "center" => "Center", "right" => "Right", _ => "Left" };

        public static string NormV(string? v) => v?.Trim().ToLowerInvariant() switch
        { "center" => "Center", "bottom" => "Bottom", _ => "Top" };

        /// <summary>Always (siempre visibles), Hover (solo al pasar el ratón) o Hidden (ocultas).</summary>
        public static string NormLabel(string? v) => v?.Trim().ToLowerInvariant() switch
        { "hover" => "Hover", "hidden" => "Hidden", _ => "Always" };

        /// <summary>Nombre de familia de letra: "" = predeterminada. Descarta valores vacíos, enormes o con caracteres de control/coma.</summary>
        public static string NormFont(string? v)
        {
            string s = (v ?? string.Empty).Trim();
            if (s.Length == 0 || s.Length > 80 || s.StartsWith("__", StringComparison.Ordinal)) return string.Empty;
            foreach (char c in s) if (char.IsControl(c) || c == ',' || c == ';') return string.Empty;
            return s.Equals("default", StringComparison.OrdinalIgnoreCase) ? string.Empty : s;
        }

        public static string NormWeight(string? v) => v?.Trim().ToLowerInvariant() switch
        { "normal" => "Normal", "semibold" => "SemiBold", "bold" => "Bold", _ => "Medium" };

        /// <summary>Stretch (estirar), Slice (marco de 9 cortes), Fit (ajustar al centro), Cover (llenar sin deformar), Tile (mosaico).</summary>
        public static string NormSkinMode(string? v) => v?.Trim().ToLowerInvariant() switch
        { "slice" => "Slice", "fit" => "Fit", "cover" => "Cover", "tile" => "Tile", _ => "Stretch" };

        public static double ClampSkinZoom(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 1.0 : Math.Clamp(v, 0.25, 4.0);

        public static double ClampSkinOffset(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : Math.Clamp(v, -400, 400);

        public static double ClampSkinInset(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : Math.Clamp(v, 0, 120);

        public static double ClampSkinSlice(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 24.0 : Math.Clamp(v, 1, 200);

        public static double ClampSkinOpacity(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 1.0 : Math.Clamp(v, 0, 1);

        public static double ClampBorder(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 1.0 : Math.Clamp(v, MinBorder, MaxBorder);

        public static double ClampRadius(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : Math.Clamp(v, MinRadius, MaxRadius);

        public static double ClampTitleSize(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? DefaultTitleSize : Math.Clamp(v, MinTitleSize, MaxTitleSize);
    }
}
