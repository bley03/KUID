using System;
using System.Linq;
using KUID.Models;

namespace KUID.Services
{
    /// <summary>
    /// Plan de rendimiento vigente, legible desde cualquier parte de la app. Solo lo escribe
    /// <see cref="PerformanceCoordinator"/> y siempre desde el hilo de interfaz.
    /// </summary>
    public static class PerformanceState
    {
        private static volatile PerformancePlan _current = PerformancePlan.Balanced;

        public static PerformancePlan Current => _current;

        /// <summary>Se dispara (en el hilo de interfaz) cada vez que cambia el plan vigente.</summary>
        public static event Action<PerformancePlan>? Changed;

        internal static void Set(PerformancePlan plan)
        {
            _current = plan;
            var handlers = Changed;
            if (handlers == null) return;

            // Un suscriptor defectuoso no debe impedir que el resto (ni el propio cambio de perfil) se complete.
            foreach (Action<PerformancePlan> h in handlers.GetInvocationList().Cast<Action<PerformancePlan>>())
            {
                try { h(plan); }
                catch (Exception ex) { Logger.Warn("Rendimiento: un suscriptor de PerformanceState.Changed falló.", ex); }
            }
        }
    }

    /// <summary>
    /// Pega la decisión de <see cref="GamingModeService"/> con la aplicación: guarda el plan vigente y lo aplica a
    /// los paneles, grupos de pestañas y servicios en segundo plano. Todo en el hilo de interfaz.
    ///
    /// Qué NO toca nunca: autoguardado, vigilante del entorno (Explorer/monitores/suspensión) ni el guardado de ajustes.
    /// </summary>
    public sealed class PerformanceCoordinator
    {
        public static PerformanceCoordinator Instance { get; } = new PerformanceCoordinator();

        private GamingModeService? _service;

        private PerformanceCoordinator() { }

        public bool IsGameActive      => _service?.GameActive ?? false;
        public string? ActiveProcess  => _service?.ActiveProcess;
        /// <summary>Lecturas de ventana realizadas desde el arranque (0 si el perfil no necesita sondeo).</summary>
        public long SampleCount       => _service?.SampleCount ?? 0;

        /// <summary>Arranca la detección. <paramref name="settings"/> se consulta en cada ciclo (los ajustes pueden cambiar).</summary>
        public void Start(Func<AppSettings> settings)
        {
            if (_service != null) return;   // idempotente

            var svc = new GamingModeService(new Win32ForegroundProbe(), settings);
            svc.PlanChanged += OnPlanChanged;
            _service = svc;
            svc.Start();                    // con perfil Gaming elegido, aplica el plan enseguida
        }

        /// <summary>Reevalúa tras un cambio de ajustes (perfil, automático, listas).</summary>
        public void Refresh() => _service?.Refresh();

        public void Stop()
        {
            GamingModeService? svc = _service;
            _service = null;
            if (svc == null) return;

            svc.PlanChanged -= OnPlanChanged;
            svc.Dispose();
        }

        /// <summary>Texto corto del estado actual, para la bandeja y la configuración.</summary>
        public string DescribeStatus(AppSettings s)
        {
            PerformanceProfile selected = PerformancePolicy.Sanitize(s.PerformanceProfile);
            PerformancePlan plan = PerformanceState.Current;

            switch (selected)
            {
                case PerformanceProfile.Gaming:
                    return "Activo: Gaming (manual)";
                case PerformanceProfile.PowerSaver:
                    return "Activo: Ahorro de recursos";
                default:
                    if (plan.Profile == PerformanceProfile.Gaming)
                    {
                        string? proc = ActiveProcess;
                        return string.IsNullOrEmpty(proc)
                            ? "Activo: Gaming (automático)"
                            : $"Activo: Gaming (automático: {proc})";
                    }
                    return s.AutoGamingMode ? "Activo: Equilibrado (vigilando juegos)" : "Activo: Equilibrado";
            }
        }

        // ── Interno ───────────────────────────────────────────────────────────

        private void OnPlanChanged(object? sender, PerformancePlan plan)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null) return;   // la app se está cerrando

            if (dispatcher.CheckAccess()) Apply(plan);
            else dispatcher.BeginInvoke(new Action(() => Apply(plan)));
        }

        private static void Apply(PerformancePlan plan)
        {
            PerformancePlan previous = PerformanceState.Current;
            if (plan == previous) return;

            Logger.Info($"Rendimiento: {previous.Profile} → {plan.Profile}.");
            PerformanceState.Set(plan);

            // Vigilante del escritorio (auto-organizar en tiempo real): es idempotente en ambos sentidos.
            if (plan.LiveDesktopWatching != previous.LiveDesktopWatching)
            {
                try
                {
                    if (plan.LiveDesktopWatching) DesktopWatcherService.Instance.Start();
                    else                          DesktopWatcherService.Instance.Stop();
                }
                catch (Exception ex) { Logger.Warn("Rendimiento: no se pudo cambiar el vigilante del escritorio.", ex); }
            }

            // Paneles y grupos de pestañas: cada uno se protege a sí mismo de sus errores.
            foreach (var fence in FenceManager.Instance.Fences.ToList())
                fence.ApplyPerformancePlan(plan);
            foreach (var group in FenceManager.Instance.TabGroups.ToList())
                group.ApplyPerformancePlan(plan);
        }
    }
}
