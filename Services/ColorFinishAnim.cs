using System;

namespace KUID.Services
{
    /// <summary>Estilos del borde animado (anima el resplandor neón) y sus límites. Lógica pura.</summary>
    public static class ColorFinishAnim
    {
        public const string Off = "off", Breath = "breath", Heartbeat = "heartbeat", Sweep = "sweep",
                            Orbit = "orbit", Flicker = "flicker", Rainbow = "rainbow", Aurora = "aurora";
        public const double MinSpeed = 0.25, MaxSpeed = 3.0;

        public static string Norm(string? value) => (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            Breath => Breath,
            Heartbeat => Heartbeat,
            Sweep => Sweep,
            Orbit => Orbit,
            Flicker => Flicker,
            Rainbow => Rainbow,
            Aurora => Aurora,
            _ => Off,
        };

        /// <summary>Estilos que animan el COLOR del halo (recorren tonos) en vez de su opacidad.</summary>
        public static bool IsHue(string style) => style is Rainbow or Aurora;

        public static double ClampSpeed(double v)
            => double.IsNaN(v) || double.IsInfinity(v) ? 1.0 : Math.Min(MaxSpeed, Math.Max(MinSpeed, v));
    }
}
