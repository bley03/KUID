using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using System.Windows.Media;

namespace KUID.Services
{
    /// <summary>
    /// Application-owned manager for FX instances. It follows WPF's render cadence only while
    /// at least one instance is running; simulation remains in the WPF-independent Runtime.
    /// </summary>
    internal sealed class FxRuntimeHostService : IDisposable
    {
        private readonly Dictionary<FxInstanceId, IDisposable> _subscriptions = new();
        private readonly Dictionary<FxInstanceId, FxInstanceState> _states = new();
        private FxRuntime? _runtime;
        private TimeSpan? _lastRenderingTime;
        private double _minimumFrameIntervalSeconds;

        /// <summary>Ritmo sin límite: sigue la pantalla (60 FPS en la mayoría) para que los efectos se vean fluidos.</summary>
        public const double UncappedFramesPerSecond = 60;
        /// <summary>
        /// Un fotograma de pantalla llega cada ~16,67 ms; con el umbral exacto, uno que llega 0,03 ms antes se descartaba
        /// y el efecto se quedaba esperando otro fotograma entero (a 30 FPS: pasos de 33/50 ms = ~24 FPS irregulares).
        /// Con esta tolerancia el ritmo es parejo.
        /// </summary>
        private const double FrameIntervalTolerance = 0.8;

        /// <summary>FPS que corresponden al «Límite de FPS» de Configuración (30 = limitado, 0 = sin límite).</summary>
        public static double TargetFpsForCap(int cap) => cap == 30 ? 30 : UncappedFramesPerSecond;

        /// <summary>Cambia el ritmo de actualización en caliente (p. ej. al cambiar el límite de FPS).</summary>
        public void SetTargetFramesPerSecond(double targetFramesPerSecond)
        {
            if (!double.IsFinite(targetFramesPerSecond)) return;
            _minimumFrameIntervalSeconds = 1.0 / Math.Clamp(targetFramesPerSecond, 1, 240);
        }
        private long _metricWindowStart = Stopwatch.GetTimestamp();
        private long _metricElapsedTicks;
        private long _metricAllocatedBytes;
        private int _metricFrames;
        private bool _renderHooked;
        private bool _disposed;

        public bool IsStarted => _runtime != null;
        public bool IsDisposed => _disposed;
        public int InstanceCount => _subscriptions.Count;
        public IReadOnlyCollection<FxInstanceId> InstanceIds => _subscriptions.Keys.ToArray();
        internal event Action? FrameAdvanced;

        public FxRuntimeHostService(double targetFramesPerSecond = 30)
        {
            if (!double.IsFinite(targetFramesPerSecond) || targetFramesPerSecond < 1 || targetFramesPerSecond > 240)
                throw new ArgumentOutOfRangeException(nameof(targetFramesPerSecond), "El ritmo debe estar entre 1 y 240 FPS.");
            _minimumFrameIntervalSeconds = 1.0 / targetFramesPerSecond;
        }

        public void Start()
        {
            ThrowIfDisposed();
            if (_runtime != null) return;
            _runtime = new FxRuntime();
        }

        public FxInstanceId CreateInstance(FxRecipe recipe, int? seed = null)
        {
            FxRuntime runtime = GetRuntime();
            FxInstanceId id = runtime.CreateInstance(recipe, seed);
            IDisposable? subscription = null;
            try
            {
                subscription = runtime.Subscribe(id, OnInstanceChanged);
                if (!runtime.TryGetSnapshot(id, out FxInstanceSnapshot? snapshot) || snapshot == null)
                    throw new InvalidOperationException("Runtime no devolvió el estado de la instancia recién creada.");

                _subscriptions.Add(id, subscription);
                _states.Add(id, snapshot.State);
                UpdateRenderingSubscription();
                subscription = null; // Ownership moved to _subscriptions.
                return id;
            }
            catch
            {
                if (_subscriptions.Remove(id, out IDisposable? registeredSubscription))
                    registeredSubscription.Dispose();
                else
                    subscription?.Dispose();
                _states.Remove(id);
                runtime.DestroyInstance(id);
                throw;
            }
        }

        public bool StartInstance(FxInstanceId id) => GetRuntime().Start(id);

        public bool PauseInstance(FxInstanceId id, FxPauseReason reason) => GetRuntime().Pause(id, reason);

        public bool ResumeInstance(FxInstanceId id, FxPauseReason reason) => GetRuntime().Resume(id, reason);

        public bool DestroyInstance(FxInstanceId id)
        {
            FxRuntime runtime = GetRuntime();
            if (!runtime.DestroyInstance(id)) return false;

            if (_subscriptions.Remove(id, out IDisposable? subscription))
                subscription.Dispose();
            _states.Remove(id);
            UpdateRenderingSubscription();
            return true;
        }

        public bool TryGetSnapshot(FxInstanceId id, out FxInstanceSnapshot? snapshot) =>
            GetRuntime().TryGetSnapshot(id, out snapshot);

        public bool ResizeInstance(FxInstanceId id, FxSurfaceSize size) =>
            GetRuntime().ResizeInstance(id, size);

        public bool SetInstanceDensity(FxInstanceId id, double density) =>
            GetRuntime().SetDensity(id, density);

        public bool SetPointer(FxInstanceId id, double x, double y, bool inside, bool pressed = false) =>
            GetRuntime().SetPointer(id, x, y, inside, pressed);

        public bool TryGetRenderFrame(FxInstanceId id, out FxRenderFrame? frame) =>
            GetRuntime().TryGetRenderFrame(id, out frame);

        /// <summary>Advances once using elapsed seconds supplied by the host clock.</summary>
        public bool Advance(double elapsedSeconds)
        {
            long started = Stopwatch.GetTimestamp();
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            bool advanced = false;
            try
            {
                advanced = GetRuntime().Advance(elapsedSeconds);
                if (advanced)
                {
                    try { FrameAdvanced?.Invoke(); }
                    catch (Exception ex) { Logger.Error("FX RENDERER: error notificando el frame al host visual.", ex); }
                }
                return advanced;
            }
            finally
            {
                if (advanced)
                {
                    _metricFrames++;
                    _metricElapsedTicks += Stopwatch.GetTimestamp() - started;
                    _metricAllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
                    LogMetricsIfDue();
                }
            }
        }

        private void LogMetricsIfDue()
        {
            long now = Stopwatch.GetTimestamp();
            double seconds = (now - _metricWindowStart) / (double)Stopwatch.Frequency;
            if (seconds < 5) return;

            double averageMs = _metricFrames == 0 ? 0
                : _metricElapsedTicks * 1000.0 / Stopwatch.Frequency / _metricFrames;
            double allocatedKbPerSecond = _metricAllocatedBytes / seconds / 1024.0;
            Logger.Info($"FX HOST METRICS: updates={_metricFrames / seconds:0.0}/s, " +
                $"advance+snapshot+dispatch={averageMs:0.00}ms/update, " +
                $"managed={allocatedKbPerSecond:0.0}KB/s, target={1.0 / _minimumFrameIntervalSeconds:0.#}FPS.");
            _metricWindowStart = now;
            _metricElapsedTicks = 0;
            _metricAllocatedBytes = 0;
            _metricFrames = 0;
        }

        private void OnInstanceChanged(FxInstanceSnapshot snapshot)
        {
            if (_disposed) return;
            if (_states.ContainsKey(snapshot.Id))
                _states[snapshot.Id] = snapshot.State;
            UpdateRenderingSubscription();
        }

        private void UpdateRenderingSubscription()
        {
            bool shouldRun = !_disposed && _states.Values.Any(state => state == FxInstanceState.Running);
            if (shouldRun == _renderHooked) return;

            _renderHooked = shouldRun;
            _lastRenderingTime = null;
            if (shouldRun)
                CompositionTarget.Rendering += OnRendering;
            else
                CompositionTarget.Rendering -= OnRendering;
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            if (e is not RenderingEventArgs renderingArgs) return;
            ProcessFrame(renderingArgs.RenderingTime);
        }

        /// <summary>
        /// Processes one WPF render timestamp. Kept internal so the host cadence can be tested
        /// without waiting on a real desktop render loop.
        /// </summary>
        internal bool ProcessFrame(TimeSpan renderingTime)
        {
            if (_disposed || !_renderHooked || _runtime == null) return false;

            if (!_lastRenderingTime.HasValue)
            {
                _lastRenderingTime = renderingTime;
                return false;
            }

            TimeSpan previous = _lastRenderingTime.Value;
            if (renderingTime <= previous) return false;

            double elapsedSeconds = (renderingTime - previous).TotalSeconds;
            if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds <= 0)
                return false;
            if (elapsedSeconds < _minimumFrameIntervalSeconds * FrameIntervalTolerance)
                return false;

            _lastRenderingTime = renderingTime;

            // Discard excess elapsed time after a stalled UI; do not build a catch-up backlog.
            elapsedSeconds = Math.Min(elapsedSeconds, FxRuntime.MaxDeltaSeconds);
            return Advance(elapsedSeconds);
        }

        public void Stop()
        {
            if (_disposed) return;
            _disposed = true;
            if (_renderHooked)
            {
                CompositionTarget.Rendering -= OnRendering;
                _renderHooked = false;
            }
            _lastRenderingTime = null;

            foreach (IDisposable subscription in _subscriptions.Values)
                subscription.Dispose();
            _subscriptions.Clear();
            _states.Clear();

            FxRuntime? runtime = _runtime;
            _runtime = null;
            runtime?.Dispose();
        }

        public void Dispose() => Stop();

        private FxRuntime GetRuntime()
        {
            ThrowIfDisposed();
            return _runtime ?? throw new InvalidOperationException("El Runtime FX del host todavía no se ha iniciado.");
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FxRuntimeHostService));
        }
    }
}
