using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace KUID.Services
{
    /// <summary>
    /// Lee el color de acento que el usuario eligió en
    /// Configuración de Windows → Personalización → Colores,
    /// y lo aplica a toda la aplicación mediante recursos dinámicos.
    ///
    /// Esto es lo que hace que KUID se sienta "integrado" con Windows 11
    /// en lugar de una app con un azul fijo: si el usuario cambia su acento
    /// del sistema, KUID cambia con él (ver el enganche en
    /// <see cref="WindowsIntegrationService"/>).
    /// </summary>
    public static class AccentColorService
    {
        private static readonly Color DefaultAccent =
            (Color)ColorConverter.ConvertFromString("#5B9CF6");

        public static Color CurrentAccent { get; private set; } = DefaultAccent;

        /// <summary>Lee el acento actual del registro de Windows. Nunca lanza excepciones.</summary>
        public static Color ReadSystemAccentColor()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");

                // "AccentColor" se guarda como 0xAABBGGRR (orden invertido de R y B).
                if (key?.GetValue("AccentColor") is int accentDword)
                {
                    byte a = (byte)((accentDword >> 24) & 0xFF);
                    byte b = (byte)((accentDword >> 16) & 0xFF);
                    byte g = (byte)((accentDword >> 8) & 0xFF);
                    byte r = (byte)(accentDword & 0xFF);
                    if (a == 0) a = 0xFF;
                    return Color.FromArgb(0xFF, r, g, b);
                }

                // Respaldo para versiones antiguas de Windows: "ColorizationColor" es ARGB estándar.
                if (key?.GetValue("ColorizationColor") is int colorizationDword)
                {
                    byte r = (byte)((colorizationDword >> 16) & 0xFF);
                    byte g = (byte)((colorizationDword >> 8) & 0xFF);
                    byte b = (byte)(colorizationDword & 0xFF);
                    return Color.FromArgb(0xFF, r, g, b);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo leer el color de acento del sistema.", ex);
            }

            return DefaultAccent;
        }

        /// <summary>Recalcula el acento del sistema y actualiza todos los recursos de la app.</summary>
        public static void ApplySystemAccent()
        {
            Color accent = ReadSystemAccentColor();
            CurrentAccent = accent;
            Apply(accent);
        }

        private static void Apply(Color accent)
        {
            Application? app = Application.Current;
            if (app == null)
                return;

            app.Resources["AppAccent"] = Freeze(new SolidColorBrush(accent));
            app.Resources["AppAccentSubtleBrush"] = Freeze(new SolidColorBrush(WithAlpha(accent, 0x1A)));
            app.Resources["AppAccentHoverBrush"] = Freeze(new SolidColorBrush(WithAlpha(accent, 0x28)));
            app.Resources["AppAccentPressedBrush"] = Freeze(new SolidColorBrush(WithAlpha(accent, 0x3A)));
            app.Resources["AppAccentBorderBrush"] = Freeze(new SolidColorBrush(WithAlpha(accent, 0x3A)));
            app.Resources["AppAccentSelectionBrush"] = Freeze(new SolidColorBrush(WithAlpha(accent, 0x40)));

            // Colores (no pinceles) para degradados y sombras de la ventana de configuración.
            app.Resources["AppAccentColor"]      = accent;
            app.Resources["AppAccentLightColor"] = Mix(accent, 255, 0.18);
            app.Resources["AppAccentDarkColor"]  = Mix(accent, 0, 0.25);
            app.Resources["AppAccentGlowColor"]  = WithAlpha(accent, 0x2E);
            app.Resources["AppAccentFadeColor"]  = WithAlpha(accent, 0x08);
        }

        // Mezcla el color con blanco (255) o negro (0) en la proporción t.
        private static Color Mix(Color c, byte target, double t) => Color.FromRgb(
            (byte)(c.R + (target - c.R) * t), (byte)(c.G + (target - c.G) * t), (byte)(c.B + (target - c.B) * t));

        private static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

        private static SolidColorBrush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }
    }
}
