using System;

namespace KUID.Services
{
    /// <summary>Modos de visibilidad en reposo de los paneles (Configuración → Comportamiento). Lógica pura, sin WPF.</summary>
    public static class RestModes
    {
        public const string Normal     = "Normal";      // siempre visibles
        public const string Ghost      = "Ghost";       // el panel entero se atenúa en reposo
        public const string CleanTitle = "CleanTitle";  // solo la barra de título se oculta en reposo

        public const double MinGhostOpacity     = 0.0;   // 0 = invisible del todo (ideal para pantallas OLED: sin píxeles fijos)
        public const double MaxGhostOpacity     = 0.80;
        public const double DefaultGhostOpacity = 0.20;

        public const double MinRestDelay     = 0.0;    // al instante
        public const double MaxRestDelay     = 10.0;
        public const double DefaultRestDelay = 1.2;    // el valor fijo de siempre

        /// <summary>Por debajo de este valor la ventana en capas casi no tiene alfa y puede dejar pasar el ratón: hay que vigilar el cursor desde fuera para reaparecer.</summary>
        public const double HitTestFloor = 0.05;

        /// <summary>Por debajo de este valor el panel se considera invisible: se pausan sus animaciones mientras tanto (no se ven y gastarían GPU).</summary>
        public const double InvisibleBelow = 0.02;

        public static bool NeedsCursorWatch(double restOpacity) => restOpacity < HitTestFloor;
        public static bool IsInvisible(double restOpacity)      => restOpacity < InvisibleBelow;

        public static string Norm(string? value) => value?.Trim().ToLowerInvariant() switch
        {
            "ghost"      => Ghost,
            "cleantitle" => CleanTitle,
            _            => Normal
        };

        /// <summary>Espera (s) con el ratón fuera antes de atenuar el panel; valores no válidos vuelven al valor por defecto.</summary>
        public static double ClampRestDelay(double value) =>
            double.IsNaN(value) || double.IsInfinity(value)
                ? DefaultRestDelay
                : Math.Clamp(value, MinRestDelay, MaxRestDelay);

        public static string DelayText(double seconds) =>
            seconds < 0.05 ? "Al instante" : seconds.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) + " s";

        public static double ClampGhost(double value) =>
            double.IsNaN(value) || double.IsInfinity(value)
                ? DefaultGhostOpacity
                : Math.Clamp(value, MinGhostOpacity, MaxGhostOpacity);
    }

    /// <summary>Globo informativo de los iconos. Lógica pura, sin WPF.</summary>
    public static class IconTooltipModes
    {
        public const string Path = "Path";   // ruta del archivo
        public const string Name = "Name";   // solo el nombre
        public const string None = "None";   // sin globo

        /// <summary>Normaliza un valor guardado; "" si no es un modo conocido (sin elegir).</summary>
        public static string Norm(string? value) => value?.Trim().ToLowerInvariant() switch
        {
            "path" => Path,
            "name" => Name,
            "none" => None,
            _      => ""
        };

        /// <summary>Modo efectivo: el elegido; si no hay ninguno, el que dejaba el ajuste antiguo (casilla «mostrar ruta» desactivada = solo nombre).</summary>
        public static string Resolve(string? mode, bool? legacyShowPath)
        {
            string m = Norm(mode);
            if (m.Length > 0) return m;
            return legacyShowPath == false ? Name : Path;
        }

        /// <summary>Texto del globo para un icono según el modo; null = no mostrar globo.</summary>
        public static string? TextFor(string mode, string? name, string? path)
        {
            string n = name ?? "";
            string p = path ?? "";
            return mode switch
            {
                None => null,
                Name => n.Length > 0 ? n : null,
                _    => p.Length > 0 ? p : (n.Length > 0 ? n : null)
            };
        }
    }

    /// <summary>Animaciones de los iconos: al pasar el ratón y al abrir una aplicación. Lógica pura, sin WPF.</summary>
    public static class IconAnimationModes
    {
        public static string NormHover(string? value) => value?.Trim().ToLowerInvariant() switch
        {
            "none" => "None",
            "lift" => "Lift",
            "pop"  => "Pop",
            "tilt" => "Tilt",
            _      => "Zoom"      // el comportamiento de siempre
        };

        public static string NormLaunch(string? value) => value?.Trim().ToLowerInvariant() switch
        {
            "none"   => "None",
            "bounce" => "Bounce",
            "ripple" => "Ripple",
            _        => "Pulse"
        };

        /// <summary>Estado de reposo-con-ratón-encima de cada modo: escala, desplazamiento vertical (px, negativo = sube) y giro (grados).</summary>
        public static (double Scale, double LiftY, double Angle) HoverTarget(string hoverMode) => hoverMode switch
        {
            "None" => (1.00,  0.0,  0.0),
            "Lift" => (1.06, -4.0,  0.0),
            "Pop"  => (1.18,  0.0,  0.0),
            "Tilt" => (1.06,  0.0, -6.0),
            _      => (1.10,  0.0,  0.0)
        };
    }
}
