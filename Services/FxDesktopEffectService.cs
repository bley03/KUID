using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using KUID.Models;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using KUID.Views.FxRenderer;

namespace KUID.Services
{
    /// <summary>
    /// Application-owned Desktop FX destination. It shares the application's Runtime host with Panel FX,
    /// but owns only per-monitor surfaces, recipes and instances.
    /// </summary>
    internal sealed class FxDesktopEffectService : IDisposable
    {
        private readonly FxRuntimeHostService _host;
        private readonly bool _demoEnabled;
        private readonly Dictionary<string, SurfaceEntry> _surfaces = new(StringComparer.OrdinalIgnoreCase);
        private FxRecipe? _recipe;
        private string _configurationKey = string.Empty;
        private bool _started;
        private bool _active;
        private bool _watchingEnvironment;
        private bool _subscribedFrames;
        private bool _disposed;
        private bool _leftButtonDown;

        public int SurfaceCount => _surfaces.Count;
        public int RunningInstanceCount => _surfaces.Values.Count(entry =>
            _host.TryGetSnapshot(entry.InstanceId, out FxInstanceSnapshot? snapshot) &&
            snapshot?.State == FxInstanceState.Running);

        public FxDesktopEffectService(FxRuntimeHostService host, bool? enableDemo = null)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _demoEnabled = enableDemo ?? string.Equals(
                Environment.GetEnvironmentVariable("KUID_FX_DESKTOP_DEMO"), "1", StringComparison.Ordinal);
        }

        public void Start(AppSettings settings)
        {
            ThrowIfDisposed();
            if (_started) return;
            Application.Current?.Dispatcher.VerifyAccess();
            _started = true;
            PerformanceState.Changed += OnPerformanceChanged;
            ApplyConfiguration(settings);
        }

        /// <summary>Applies the persisted global Desktop FX settings without coupling them to Panel FX.</summary>
        public void ApplyConfiguration(AppSettings settings)
        {
            ThrowIfDisposed();
            if (!_started) throw new InvalidOperationException("Desktop FX todavía no se ha iniciado.");
            ArgumentNullException.ThrowIfNull(settings);
            Application.Current?.Dispatcher.VerifyAccess();

            FxEffectSettings configuration = settings.DesktopFx?.Copy() ?? new FxEffectSettings
            {
                Enabled = settings.DesktopFxEnabled,
                RecipeId = settings.DesktopFxRecipeId,
                Intensity = settings.DesktopFxIntensity,
                Speed = settings.DesktopFxSpeed,
                Colors = settings.DesktopFxColors ?? new()
            };
            configuration.Sanitize();
            bool shouldBeActive = _demoEnabled || configuration.Enabled;
            if (!shouldBeActive)
            {
                Deactivate();
                _configurationKey = configuration.ConfigurationKey();
                return;
            }

            if (!TryBuildRecipe(configuration, out FxRecipe recipe))
            {
                Logger.Warn($"Desktop FX: no se pudo resolver la receta global '{configuration.RecipeId}'.");
                Deactivate();
                return;
            }

            string key = string.Join("|", _demoEnabled, configuration.ConfigurationKey());
            bool changed = !_active || key != _configurationKey;
            _recipe = recipe;
            _configurationKey = key;
            if (!changed)
            {
                Reconcile("configuración sin cambios");
                return;
            }

            if (!_active)
            {
                DesktopEnvironmentWatcher.Instance.EnvironmentChanged += OnEnvironmentChanged;
                _watchingEnvironment = true;
                _host.FrameAdvanced += OnFrameAdvanced;
                _subscribedFrames = true;
                _active = true;
                Logger.Info($"Desktop FX: activado con receta '{recipe.Id}'{(_demoEnabled ? " (demo de desarrollo)" : string.Empty)}.");
            }

            ReplaceInstances(recipe);
            Reconcile("configuración aplicada");
        }

        private bool TryBuildRecipe(FxEffectSettings configuration, out FxRecipe recipe)
        {
            recipe = new FxRecipe();
            if (!FxLibrary.TryGetBuiltin(configuration.RecipeId, out FxRecipe definition)) return false;
            recipe = configuration.ApplyTo(definition);
            return recipe.Layers.Count > 0 || recipe.Surfaces.Count > 0;
        }

        private void ReplaceInstances(FxRecipe recipe)
        {
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                try
                {
                    FxInstanceId replacement = _host.CreateInstance(recipe);
                    FxInstanceId previous = entry.InstanceId;
                    entry.InstanceId = replacement;
                    _host.DestroyInstance(previous);
                    Synchronize(entry);
                }
                catch (Exception ex)
                {
                    Logger.Error($"Desktop FX: no se pudo aplicar la nueva configuración a '{entry.Monitor.DeviceName}'.", ex);
                }
            }
        }

        private void OnEnvironmentChanged(string reasons)
        {
            try { Reconcile(reasons); }
            catch (Exception ex) { Logger.Error("Desktop FX: falló la reconciliación del escritorio.", ex); }
        }

        private void Reconcile(string reason)
        {
            if (!_active || _disposed || _recipe == null) return;
            Application.Current?.Dispatcher.VerifyAccess();

            IReadOnlyList<MonitorInfo> monitors = MonitorService.GetMonitors();
            var validMonitors = monitors
                .Where(m => !string.IsNullOrWhiteSpace(m.DeviceName) && m.WorkArea.Width > 0 && m.WorkArea.Height > 0)
                .GroupBy(m => m.DeviceName, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToDictionary(m => m.DeviceName, StringComparer.OrdinalIgnoreCase);

            foreach (var pair in _surfaces.ToArray())
                if (!validMonitors.ContainsKey(pair.Key)) CloseSurface(pair.Key, pair.Value);

            foreach (MonitorInfo monitor in validMonitors.Values)
            {
                if (_surfaces.TryGetValue(monitor.DeviceName, out SurfaceEntry? existing))
                {
                    if (existing.Monitor != monitor)
                    {
                        existing.Monitor = monitor;
                        existing.Window.UpdateMonitor(monitor);
                        Synchronize(existing);
                    }
                    else
                    {
                        // Explorer restarts and resume can disturb native window styles without changing topology.
                        existing.Window.RefreshNativePlacement();
                    }
                    continue;
                }

                CreateSurface(monitor, _recipe);
            }

            Logger.Info($"Desktop FX: reconciliación ({reason}); monitores={validMonitors.Count}, " +
                $"superficies={_surfaces.Count}, instancias activas={RunningInstanceCount}.");
        }

        private void CreateSurface(MonitorInfo monitor, FxRecipe recipe)
        {
            FxInstanceId instanceId = _host.CreateInstance(recipe);
            DesktopFxSurfaceWindow? window = null;
            SurfaceEntry? entry = null;
            try
            {
                window = new DesktopFxSurfaceWindow(monitor);
                entry = new SurfaceEntry(monitor, window, instanceId);
                _surfaces.Add(monitor.DeviceName, entry);
                window.RenderVisual.SizeChanged += entry.SizeChangedHandler = (_, _) => Synchronize(entry);
                window.Closed += entry.ClosedHandler = (_, _) => OnSurfaceClosed(monitor.DeviceName, entry);
                window.PrepareHandle();
                window.Show();
                Synchronize(entry);
                Logger.Info($"Desktop FX: instancia {instanceId} enlazada a '{monitor.DeviceName}', " +
                    $"workArea=({monitor.WorkArea.Left},{monitor.WorkArea.Top},{monitor.WorkArea.Width}x{monitor.WorkArea.Height}), " +
                    $"dpiScale={monitor.DpiScale:0.###}, Topmost=False.");
            }
            catch (Exception ex)
            {
                if (entry != null)
                    CloseSurface(monitor.DeviceName, entry);
                else
                {
                    try { window?.Close(); } catch { }
                    _host.DestroyInstance(instanceId);
                }
                Logger.Error($"Desktop FX: no se pudo crear la superficie para '{monitor.DeviceName}'.", ex);
            }
        }

        private void Synchronize(SurfaceEntry entry)
        {
            if (_disposed || !_active || !_surfaces.TryGetValue(entry.Monitor.DeviceName, out SurfaceEntry? current) ||
                !ReferenceEquals(current, entry)) return;

            var size = new FxSurfaceSize(entry.Window.RenderVisual.ActualWidth, entry.Window.RenderVisual.ActualHeight);
            bool validSize = size.IsValid;
            _host.ResizeInstance(entry.InstanceId, validSize ? size : FxSurfaceSize.Empty);
            if (!entry.Window.IsVisible || !validSize)
            {
                if (_host.TryGetSnapshot(entry.InstanceId, out FxInstanceSnapshot? snapshot) && snapshot?.State == FxInstanceState.Running)
                    _host.PauseInstance(entry.InstanceId, FxPauseReason.OwnerHidden);
                return;
            }

            if (!_host.TryGetSnapshot(entry.InstanceId, out FxInstanceSnapshot? currentState) || currentState == null ||
                currentState.State is FxInstanceState.Faulted or FxInstanceState.Disposed) return;

            // Perfil de rendimiento: Gaming retira el efecto (sin dejar partículas congeladas); Ahorro lo aligera.
            PerformancePlan plan = PerformanceState.Current;
            if (!plan.AmbientFx)
            {
                if ((currentState.PauseReasons & FxPauseReason.PerformancePolicy) == 0)
                    _host.PauseInstance(entry.InstanceId, FxPauseReason.PerformancePolicy);
                entry.Window.RenderVisual.SetFrames(Array.Empty<FxRenderFrame>());
                return;
            }
            if ((currentState.PauseReasons & FxPauseReason.PerformancePolicy) != 0)
            {
                _host.ResumeInstance(entry.InstanceId, FxPauseReason.PerformancePolicy);
                if (!_host.TryGetSnapshot(entry.InstanceId, out currentState) || currentState == null ||
                    currentState.State is FxInstanceState.Faulted or FxInstanceState.Disposed) return;
            }
            if (entry.AppliedDensity != plan.ParticleDensity &&
                _host.SetInstanceDensity(entry.InstanceId, plan.ParticleDensity))
                entry.AppliedDensity = plan.ParticleDensity;

            if (currentState.State == FxInstanceState.Created)
                _host.StartInstance(entry.InstanceId);
            else if (currentState.State == FxInstanceState.Paused &&
                     (currentState.PauseReasons & FxPauseReason.OwnerHidden) != 0)
                _host.ResumeInstance(entry.InstanceId, FxPauseReason.OwnerHidden);

            RefreshFrame(entry);
        }

        private void OnPerformanceChanged(PerformancePlan _)
        {
            if (_disposed || !_active) return;
            foreach (SurfaceEntry entry in _surfaces.Values.ToArray()) Synchronize(entry);
        }

        private void OnFrameAdvanced()
        {
            if (!_active || _disposed) return;
            bool buttonDown = (GetAsyncKeyState(VkLeftButton) & 0x8000) != 0;
            bool pressed = buttonDown && !_leftButtonDown;
            _leftButtonDown = buttonDown;
            bool hasPointer = GetCursorPos(out NativePoint pointer);
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                if (!_host.TryGetSnapshot(entry.InstanceId, out FxInstanceSnapshot? snapshot) ||
                    snapshot?.State != FxInstanceState.Running) continue;
                if (hasPointer)
                {
                    var bounds = entry.Monitor.WorkArea;
                    double scale = double.IsFinite(entry.Monitor.DpiScale) && entry.Monitor.DpiScale > 0
                        ? entry.Monitor.DpiScale : 1.0;
                    bool inside = pointer.X >= bounds.Left && pointer.X < bounds.Right &&
                        pointer.Y >= bounds.Top && pointer.Y < bounds.Bottom;
                    _host.SetPointer(entry.InstanceId,
                        (pointer.X - bounds.Left) / scale, (pointer.Y - bounds.Top) / scale,
                        inside, inside && pressed);
                }
                RefreshFrame(entry);
            }
        }

        private void RefreshFrame(SurfaceEntry entry)
        {
            try
            {
                if (!_host.TryGetRenderFrame(entry.InstanceId, out FxRenderFrame? frame) || frame == null) return;
                entry.FrameBuffer[0] = frame;
                entry.Window.RenderVisual.SetFrames(entry.FrameBuffer);
            }
            catch (Exception ex)
            {
                Logger.Error($"Desktop FX: no se pudo presentar la instancia de '{entry.Monitor.DeviceName}'.", ex);
            }
        }

        private void OnSurfaceClosed(string deviceName, SurfaceEntry entry)
        {
            if (entry.ClosingFromService || !_surfaces.TryGetValue(deviceName, out SurfaceEntry? current) ||
                !ReferenceEquals(current, entry)) return;

            _surfaces.Remove(deviceName);
            DetachEntryEvents(entry);
            entry.Window.RenderVisual.SetFrames(Array.Empty<FxRenderFrame>());
            _host.DestroyInstance(entry.InstanceId);
            Logger.Warn($"Desktop FX: la superficie '{deviceName}' se cerró fuera del servicio; " +
                "se liberó su instancia. Se recreará en la siguiente reconciliación.");
        }

        private void CloseSurface(string deviceName, SurfaceEntry entry)
        {
            if (!_surfaces.TryGetValue(deviceName, out SurfaceEntry? current) || !ReferenceEquals(current, entry)) return;
            entry.ClosingFromService = true;
            DetachEntryEvents(entry);
            entry.Window.RenderVisual.SetFrames(Array.Empty<FxRenderFrame>());
            try
            {
                if (!entry.Window.IsClosed) entry.Window.Close();
            }
            catch (Exception ex)
            {
                entry.ClosingFromService = false;
                entry.Window.RenderVisual.Visibility = Visibility.Collapsed;
                Logger.Error($"Desktop FX: no se pudo cerrar la superficie '{deviceName}'.", ex);
            }

            if (entry.Window.IsClosed)
            {
                _surfaces.Remove(deviceName);
                _host.DestroyInstance(entry.InstanceId);
                Logger.Info($"Desktop FX: superficie e instancia liberadas para '{deviceName}'.");
            }
            else
            {
                // Keep ownership so a later reconciliation or application exit can retry Close().
                entry.Window.RenderVisual.SizeChanged += entry.SizeChangedHandler;
                entry.Window.Closed += entry.ClosedHandler;
                entry.ClosingFromService = false;
                _host.PauseInstance(entry.InstanceId, FxPauseReason.OwnerHidden);
            }
        }

        private static void DetachEntryEvents(SurfaceEntry entry)
        {
            entry.Window.RenderVisual.SizeChanged -= entry.SizeChangedHandler;
            entry.Window.Closed -= entry.ClosedHandler;
        }

        private void Deactivate()
        {
            if (!_active && _surfaces.Count == 0) return;
            if (_watchingEnvironment)
            {
                DesktopEnvironmentWatcher.Instance.EnvironmentChanged -= OnEnvironmentChanged;
                _watchingEnvironment = false;
            }
            if (_subscribedFrames)
            {
                _host.FrameAdvanced -= OnFrameAdvanced;
                _subscribedFrames = false;
            }
            foreach (var pair in _surfaces.ToArray()) CloseSurface(pair.Key, pair.Value);
            _active = false;
            _recipe = null;
            Logger.Info("Desktop FX: destino desactivado y superficies liberadas.");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _started = false;
            PerformanceState.Changed -= OnPerformanceChanged;
            Deactivate();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FxDesktopEffectService));
        }

        private sealed class SurfaceEntry
        {
            public MonitorInfo Monitor { get; set; }
            public double AppliedDensity { get; set; } = 1.0;
            public DesktopFxSurfaceWindow Window { get; }
            public FxInstanceId InstanceId { get; set; }
            public FxRenderFrame[] FrameBuffer { get; } = new FxRenderFrame[1];
            public SizeChangedEventHandler SizeChangedHandler { get; set; } = null!;
            public EventHandler ClosedHandler { get; set; } = null!;
            public bool ClosingFromService { get; set; }

            public SurfaceEntry(MonitorInfo monitor, DesktopFxSurfaceWindow window, FxInstanceId instanceId)
            {
                Monitor = monitor;
                Window = window;
                InstanceId = instanceId;
            }
        }

        private const int VkLeftButton = 0x01;
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct NativePoint { public int X; public int Y; }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetCursorPos(out NativePoint point);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);
    }
}
