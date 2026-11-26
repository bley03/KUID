using System;
using System.Collections.Generic;
using System.Threading;
using KUID.Models;

namespace KUID.Services
{
    /// <summary>
    /// Decide en cada momento qué <see cref="PerformancePlan"/> está vigente.
    ///
    /// Coste en reposo:
    ///  • Perfil Gaming o Ahorro, o «Gaming automático» desactivado → NO hay temporizador (coste cero).
    ///  • Balanced + automático → una lectura ligera de la ventana en primer plano cada 2 s.
    ///
    /// El evento <see cref="PlanChanged"/> se dispara en un hilo del pool: quien lo reciba y toque la
    /// interfaz debe pasar por el Dispatcher.
    /// </summary>
    public sealed class GamingModeService : IDisposable
    {
        public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(2);

        private readonly IForegroundProbe _probe;
        private readonly Func<AppSettings> _settings;
        private readonly TimeSpan _interval;
        private readonly GameStateTracker _tracker = new GameStateTracker(enterAfter: 2, exitAfter: 3);
        private readonly object _gate = new object();

        private Timer? _timer;
        private bool _started;
        private bool _disposed;
        private PerformancePlan _plan = PerformancePlan.Balanced;
        private string? _activeProcess;

        /// <summary>Se dispara solo cuando el plan realmente cambia.</summary>
        public event EventHandler<PerformancePlan>? PlanChanged;

        /// <param name="interval">Intervalo de sondeo. <see cref="Timeout.InfiniteTimeSpan"/> = sin temporizador (pruebas: se llama a Tick a mano).</param>
        public GamingModeService(IForegroundProbe probe, Func<AppSettings> settings, TimeSpan? interval = null)
        {
            _probe    = probe ?? throw new ArgumentNullException(nameof(probe));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _interval = interval ?? DefaultInterval;
        }

        public PerformancePlan CurrentPlan { get { lock (_gate) return _plan; } }
        public bool GameActive             { get { lock (_gate) return _tracker.Active; } }
        public string? ActiveProcess       { get { lock (_gate) return _activeProcess; } }
        /// <summary>Número de lecturas de ventana realizadas (para medir el coste real del modo).</summary>
        public long SampleCount            { get { return Interlocked.Read(ref _samples); } }
        private long _samples;

        public void Start()
        {
            PerformancePlan? changed;
            lock (_gate)
            {
                if (_disposed || _started) return;
                _started = true;
                changed = EvaluateLocked();
            }
            Raise(changed);
        }

        public void Stop()
        {
            lock (_gate)
            {
                _started = false;
                DisposeTimerLocked();
                _tracker.Reset();
                _activeProcess = null;
            }
        }

        /// <summary>Reevalúa tras un cambio de ajustes (perfil, automático, listas…).</summary>
        public void Refresh()
        {
            PerformancePlan? changed;
            lock (_gate)
            {
                if (_disposed || !_started) return;
                changed = EvaluateLocked();
            }
            Raise(changed);
        }

        /// <summary>Una muestra: lee la ventana, actualiza la histéresis y reevalúa. Interno para poder probarlo sin reloj.</summary>
        internal void Tick()
        {
            PerformancePlan? changed;
            lock (_gate)
            {
                if (_disposed || !_started) return;

                AppSettings s = _settings();
                if (!PerformancePolicy.NeedsGameDetection(s.PerformanceProfile, s.AutoGamingMode))
                {
                    changed = EvaluateLocked();   // el ajuste cambió desde el último ciclo
                }
                else
                {
                    Interlocked.Increment(ref _samples);
                    ForegroundSnapshot? snap = _probe.Sample();

                    bool candidate = GameDetection.IsGameCandidate(
                        snap,
                        ProcessNames.NormalizeAll(s.GamingProcesses),
                        ProcessNames.NormalizeAll(s.GamingIgnoredProcesses),
                        s.GamingDetectFullscreen);

                    bool wasActive = _tracker.Active;
                    _tracker.Update(candidate);
                    if (_tracker.Active)
                    {
                        if (candidate && snap.HasValue) _activeProcess = snap.Value.ProcessName;
                    }
                    else
                    {
                        _activeProcess = null;
                    }

                    changed = EvaluateLocked();
                    if (wasActive != _tracker.Active)
                        Logger.Info(_tracker.Active
                            ? $"Gaming Mode: juego detectado ({(string.IsNullOrEmpty(_activeProcess) ? "pantalla completa" : _activeProcess)})."
                            : "Gaming Mode: el juego ya no está en primer plano.");
                }
            }
            Raise(changed);
        }

        // ── Interno ───────────────────────────────────────────────────────────

        /// <summary>Recalcula plan y temporizador. Devuelve el plan nuevo si cambió, o null. Requiere _gate.</summary>
        private PerformancePlan? EvaluateLocked()
        {
            AppSettings s = _settings();
            bool polling = PerformancePolicy.NeedsGameDetection(s.PerformanceProfile, s.AutoGamingMode);

            if (polling)
            {
                if (_timer == null && _interval != Timeout.InfiniteTimeSpan && _interval > TimeSpan.Zero)
                    _timer = new Timer(_ => OnTimer(), null, _interval, _interval);
            }
            else
            {
                DisposeTimerLocked();
                _tracker.Reset();            // sin sondeo no hay juego «detectado»
                _activeProcess = null;
            }

            var effective = PerformancePolicy.Resolve(s.PerformanceProfile, s.AutoGamingMode, _tracker.Active);
            PerformancePlan next = PerformancePolicy.PlanFor(effective);

            if (next == _plan) return null;
            _plan = next;
            Logger.Info($"Rendimiento: perfil efectivo {next.Profile}.");
            return next;
        }

        private void OnTimer()
        {
            try { Tick(); }
            catch (Exception ex)
            {
                // Un fallo en un tick no debe matar el temporizador del pool ni la app.
                Logger.Warn("Gaming Mode: error en el ciclo de detección.", ex);
            }
        }

        private void DisposeTimerLocked()
        {
            _timer?.Dispose();
            _timer = null;
        }

        private void Raise(PerformancePlan? plan)
        {
            if (plan == null) return;
            try { PlanChanged?.Invoke(this, plan); }
            catch (Exception ex)
            {
                // Un suscriptor defectuoso no debe impedir que el resto reciba el cambio ni romper el sondeo.
                Logger.Warn("Gaming Mode: un suscriptor de PlanChanged lanzó una excepción.", ex);
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                _started = false;
                DisposeTimerLocked();
            }
        }
    }
}
