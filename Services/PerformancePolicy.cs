using System;
using KUID.Models;

namespace KUID.Services
{
    /// <summary>
    /// Qué está permitido hacer a KUID bajo un perfil. Es un valor inmutable: los servicios lo consultan
    /// y se adaptan; nadie decide por su cuenta si «está en modo juego».
    ///
    /// NO hay ningún interruptor para el autoguardado ni para el vigilante del entorno (reinicio de Explorer,
    /// cambios de pantalla, suspensión): son esenciales y siguen activos en todos los perfiles.
    /// </summary>
    public sealed record PerformancePlan(
        PerformanceProfile Profile,
        bool Animations,          // animaciones de panel (fundidos, colapso, etc.)
        bool VisualEffects,       // desenfoques, sombras y cristal opcionales
        bool TrayNotifications,   // globos/avisos de la bandeja
        bool LiveDesktopWatching, // vigilante del escritorio (auto-organizar en tiempo real)
        bool LivePortalRefresh,   // FileSystemWatcher de los portales de carpeta
        bool UpdateChecks)        // comprobaciones de actualización en segundo plano
    {
        /// <summary>
        /// Partículas y efectos ambientales (de panel y de escritorio). Con false desaparecen limpiamente (no se congelan).
        /// El borde animado y los acabados de color NO dependen de esto: siguen activos en todos los perfiles
        /// (pausan solos con un juego a pantalla completa o con el usuario ausente).
        /// </summary>
        public bool AmbientFx { get; init; } = true;

        /// <summary>Multiplicador de partículas de los efectos (1 = las del efecto; menos = más ligero).</summary>
        public double ParticleDensity { get; init; } = 1.0;

        /// <summary>30 = los efectos van a 30 fps; 0 = el «Límite de FPS» que haya elegido el usuario.</summary>
        public int FpsCap { get; init; } = 0;

        public static readonly PerformancePlan Balanced =
            new(PerformanceProfile.Balanced, true, true, true, true, true, true);

        // Gaming: sin partículas ni sombras (el efecto se retira, no se congela); el borde animado se conserva.
        public static readonly PerformancePlan Gaming =
            new(PerformanceProfile.Gaming, false, false, false, false, false, false)
            { AmbientFx = false, ParticleDensity = 0.0, FpsCap = 30 };

        // Ahorro: los efectos siguen vivos pero ligeros: 30 fps y menos partículas; sin transiciones ni sombras.
        public static readonly PerformancePlan PowerSaver =
            new(PerformanceProfile.PowerSaver, false, false, true, true, true, false)
            { AmbientFx = true, ParticleDensity = 0.4, FpsCap = 30 };
    }

    /// <summary>Decisiones de perfil. LÓGICA PURA (se prueba sin interfaz).</summary>
    public static class PerformancePolicy
    {
        /// <summary>Un valor de perfil ilegible (JSON editado a mano, versión futura) vuelve a Balanced.</summary>
        public static PerformanceProfile Sanitize(PerformanceProfile selected) =>
            Enum.IsDefined(typeof(PerformanceProfile), selected) ? selected : PerformanceProfile.Balanced;

        /// <summary>
        /// Perfil efectivo: solo Balanced puede subir a Gaming automáticamente. Quien eligió Gaming ya está
        /// en Gaming, y quien eligió Ahorro lo conserva aunque haya un juego (no se le sube el consumo sin pedirlo).
        /// </summary>
        public static PerformanceProfile Resolve(PerformanceProfile selected, bool autoGaming, bool gameActive)
        {
            selected = Sanitize(selected);
            return selected == PerformanceProfile.Balanced && autoGaming && gameActive
                ? PerformanceProfile.Gaming
                : selected;
        }

        public static PerformancePlan PlanFor(PerformanceProfile effective) => Sanitize(effective) switch
        {
            PerformanceProfile.Gaming     => PerformancePlan.Gaming,
            PerformanceProfile.PowerSaver => PerformancePlan.PowerSaver,
            _                             => PerformancePlan.Balanced
        };

        /// <summary>
        /// ¿Hace falta vigilar la ventana en primer plano? Solo en Balanced con detección automática.
        /// En cualquier otro caso el sondeo ni siquiera existe: coste cero en reposo.
        /// </summary>
        public static bool NeedsGameDetection(PerformanceProfile selected, bool autoGaming) =>
            autoGaming && Sanitize(selected) == PerformanceProfile.Balanced;
    }
}
