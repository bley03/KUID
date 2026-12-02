using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KUID.Models;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using KUID.Views;
using KUID.Views.FxRenderer;

namespace KUID.Services
{
    /// <summary>
    /// One application-owned Runtime host with independently owned Fence instances and visuals.
    /// It never creates windows: each FxRenderVisual remains inside its Fence content tree.
    /// </summary>
    internal sealed class FxPanelEffectService : IDisposable
    {
        private readonly FxRuntimeHostService _host;
        private readonly Dictionary<string, PanelEntry> _panels = new(StringComparer.Ordinal);
        private readonly bool _demoEnabled;
        private bool _started;
        private bool _disposed;

        public int PanelCount => _panels.Count;
        public int RunningInstanceCount => _panels.Values.Count(entry =>
            _host.TryGetSnapshot(entry.InstanceId, out FxInstanceSnapshot? snapshot) &&
            snapshot?.State == FxInstanceState.Running);

        public FxPanelEffectService(FxRuntimeHostService host, bool? enableDemo = null)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _demoEnabled = enableDemo ?? string.Equals(
                Environment.GetEnvironmentVariable("KUID_FX_PANEL_DEMO"), "1", StringComparison.Ordinal);
        }

        public void Start()
        {
            ThrowIfDisposed();
            if (_started) return;
            Application.Current?.Dispatcher.VerifyAccess();
            _host.Start();
            _host.FrameAdvanced += OnFrameAdvanced;
            PerformanceState.Changed += OnPerformanceChanged;
            _started = true;
        }

        /// <summary>Registers the persisted recipe for a Fence, or the opt-in development scene.</summary>
        public bool RegisterFence(FencePanel panel, FxRenderVisual visual, FxEffectSettings? configuration)
        {
            EnsureStarted();
            ArgumentNullException.ThrowIfNull(panel);
            ArgumentNullException.ThrowIfNull(visual);
            Application.Current?.Dispatcher.VerifyAccess();

            string fenceId = panel.FenceId;
            FxEffectSettings settings = configuration?.Copy() ?? new FxEffectSettings();
            settings.Sanitize();
            string resolvedId = settings.RecipeId;
            FxRecipe recipe;
            bool isDemo = false;
            if (!settings.Enabled)
            {
                if (!_demoEnabled)
                {
                    // Disabling an effect releases the instance but keeps its settings on FenceData.
                    UnregisterFence(fenceId);
                    return false;
                }
                recipe = CreateDemoRecipe(fenceId);
                resolvedId = "__panel_demo__";
                isDemo = true;
            }
            else if (!FxLibrary.TryGetBuiltin(resolvedId, out FxRecipe definition))
            {
                Logger.Warn($"Panel FX: no se encontró la receta interna '{resolvedId}' para Fence '{fenceId}'.");
                return false;
            }
            else recipe = settings.ApplyTo(definition);

            string configKey = isDemo ? resolvedId : settings.ConfigurationKey();

            if (_panels.TryGetValue(fenceId, out PanelEntry? current))
            {
                if (ReferenceEquals(current.Panel, panel) && ReferenceEquals(current.Visual, visual) &&
                    current.ConfigurationKey == configKey)
                {
                    Synchronize(current);
                    return true;
                }

                UnregisterEntry(fenceId, current);
            }

            FxInstanceId instanceId = Attach(fenceId, panel, visual, configKey, recipe, pointer: true, isBorder: false);

            Logger.Info($"Panel FX: instancia {instanceId} asociada a FenceId='{fenceId}', " +
                $"recipe='{(isDemo ? "development-demo" : resolvedId)}', enabled={settings.Enabled}, " +
                $"intensity={settings.Intensity:0.##}, speed={settings.Speed:0.##}, panels={_panels.Count}.");
            return true;
        }

        /// <summary>Slot del efecto de borde de un Fence: su instancia es independiente de la del tema animado.</summary>
        public const string BorderSlot = "#border";

        /// <summary>
        /// Registra (o quita, si está desactivado) el efecto de borde de un Fence. No pertenece al tema animado:
        /// tiene su propia instancia y su propio visual, y se adapta al color del borde y al tamaño del panel.
        /// </summary>
        public bool RegisterBorder(FencePanel panel, FxRenderVisual visual, FxBorderSettings? settings, string? autoColor)
        {
            EnsureStarted();
            ArgumentNullException.ThrowIfNull(panel);
            ArgumentNullException.ThrowIfNull(visual);
            Application.Current?.Dispatcher.VerifyAccess();

            string key = panel.FenceId + BorderSlot;
            FxBorderSettings clean = settings?.Copy() ?? new FxBorderSettings();
            clean.Sanitize();
            if (!clean.Enabled)
            {
                UnregisterFence(key);
                return false;
            }

            double width = panel.MainGrid.ActualWidth, height = panel.MainGrid.ActualHeight;
            string color = FxBorderRecipes.EffectiveColor(clean, autoColor);
            string configKey = "border|" + clean.ConfigurationKey(color, FxBorderSettings.SizeBucket(width, height));

            if (_panels.TryGetValue(key, out PanelEntry? current))
            {
                if (ReferenceEquals(current.Panel, panel) && ReferenceEquals(current.Visual, visual) &&
                    current.ConfigurationKey == configKey)
                {
                    Synchronize(current);
                    return true;
                }
                UnregisterEntry(key, current);
            }

            FxRecipe recipe = FxBorderRecipes.Build(clean, color, width, height);
            FxInstanceId instanceId = Attach(key, panel, visual, configKey, recipe, pointer: false, isBorder: true);
            Logger.Info($"Panel FX: borde {instanceId} asociado a FenceId='{panel.FenceId}', estilo='{clean.Style}', color={color}.");
            return true;
        }

        /// <summary>Aplica el «Límite de FPS» de Configuración al ritmo de los efectos (0 = sin límite → fluido).</summary>
        public void ApplyFpsCap(int cap)
        {
            _userFpsCap = cap;
            ApplyEffectiveFps();
        }

        private int _userFpsCap;

        /// <summary>Ahorro y Gaming fijan 30 fps; Equilibrado respeta el «Límite de FPS» del usuario. El host es compartido con Desktop FX.</summary>
        private void ApplyEffectiveFps()
        {
            int cap = PerformanceState.Current.FpsCap == 30 ? 30 : _userFpsCap;
            _host.SetTargetFramesPerSecond(FxRuntimeHostService.TargetFpsForCap(cap));
        }

        public void UnregisterBorder(string fenceId) => UnregisterFence(fenceId + BorderSlot);

        /// <summary>Crea la instancia y conecta los eventos del Fence. Compartido por el tema animado y el efecto de borde.</summary>
        private FxInstanceId Attach(string key, FencePanel panel, FxRenderVisual visual, string configKey,
            FxRecipe recipe, bool pointer, bool isBorder)
        {
            FxInstanceId instanceId = _host.CreateInstance(recipe);
            var entry = new PanelEntry(key, panel, visual, configKey, instanceId) { IsBorder = isBorder };
            _panels.Add(key, entry);
            panel.ContentBorder.IsVisibleChanged += entry.VisibilityHandler = (_, _) => Synchronize(entry);
            visual.IsVisibleChanged += entry.VisualVisibilityHandler = (_, _) => Synchronize(entry);
            panel.ContentBorder.SizeChanged += entry.SizeChangedHandler = (_, _) => Synchronize(entry);
            // Al arrancar, el visual se hace visible antes de su primer layout (tamaño 0) y quedaba pausado
            // hasta que algo no relacionado lo despertaba. Su propio cambio de tamaño debe reanudarlo.
            visual.SizeChanged += entry.VisualSizeChangedHandler = (_, _) => Synchronize(entry);
            if (pointer)
            {
                panel.MainGrid.PreviewMouseMove += entry.PointerMoveHandler = (_, e) => ForwardPointer(entry, e, pressed: e.LeftButton == MouseButtonState.Pressed);
                panel.MainGrid.PreviewMouseLeftButtonDown += entry.PointerDownHandler = (_, e) => ForwardPointer(entry, e, pressed: true);
                panel.MainGrid.PreviewMouseLeftButtonUp += entry.PointerUpHandler = (_, e) => ForwardPointer(entry, e, pressed: false);
                panel.MainGrid.MouseLeave += entry.PointerLeaveHandler = (_, _) => _host.SetPointer(entry.InstanceId, 0, 0, inside: false);
            }
            panel.StateChanged += entry.StateChangedHandler = (_, _) => Synchronize(entry);
            visual.Visibility = Visibility.Visible;
            Synchronize(entry);
            return instanceId;
        }

        public void UnregisterFence(string fenceId)
        {
            if (_disposed || string.IsNullOrWhiteSpace(fenceId)) return;
            Application.Current?.Dispatcher.VerifyAccess();
            if (_panels.TryGetValue(fenceId, out PanelEntry? entry))
                UnregisterEntry(fenceId, entry);
        }

        private void Synchronize(PanelEntry entry)
        {
            if (_disposed || !_panels.TryGetValue(entry.FenceId, out PanelEntry? current) ||
                !ReferenceEquals(current, entry)) return;

            // El visual cubre toda la ventana (barra de título incluida), así que un panel enrollado sigue mostrando
            // su efecto sobre la barra. Solo se pausa si el panel no se ve o está minimizado.
            bool visible = entry.Panel.IsVisible && entry.Panel.WindowState != WindowState.Minimized &&
                entry.Visual.IsVisible;
            entry.Visual.Opacity = 1.0;
            FxSurfaceSize size = new(entry.Visual.ActualWidth, entry.Visual.ActualHeight);
            bool validSize = size.IsValid;
            _host.ResizeInstance(entry.InstanceId, validSize ? size : FxSurfaceSize.Empty);

            if (!_host.TryGetSnapshot(entry.InstanceId, out FxInstanceSnapshot? currentState) || currentState == null ||
                currentState.State is FxInstanceState.Faulted or FxInstanceState.Disposed)
                return;

            if (!visible || !validSize)
            {
                _host.SetPointer(entry.InstanceId, 0, 0, inside: false);
                if ((currentState.PauseReasons & FxPauseReason.OwnerHidden) == 0)
                    _host.PauseInstance(entry.InstanceId, FxPauseReason.OwnerHidden);
                return;
            }

            PerformancePlan plan = PerformanceState.Current;
            if (!plan.AmbientFx)
            {
                if ((currentState.PauseReasons & FxPauseReason.PerformancePolicy) == 0)
                    _host.PauseInstance(entry.InstanceId, FxPauseReason.PerformancePolicy);
                // El efecto se retira por completo: sin esto el visual conservaba el último fotograma y las partículas
                // se quedaban congeladas sobre el panel.
                entry.Visual.SetFrames(Array.Empty<FxRenderFrame>());
                return;
            }
            ApplyPlanDensity(entry, plan.ParticleDensity);

            if ((currentState.PauseReasons & FxPauseReason.OwnerHidden) != 0)
                _host.ResumeInstance(entry.InstanceId, FxPauseReason.OwnerHidden);
            if ((currentState.PauseReasons & FxPauseReason.PerformancePolicy) != 0)
                _host.ResumeInstance(entry.InstanceId, FxPauseReason.PerformancePolicy);
            if (!_host.TryGetSnapshot(entry.InstanceId, out currentState) || currentState == null ||
                currentState.State is FxInstanceState.Faulted or FxInstanceState.Disposed)
                return;

            if (currentState.State == FxInstanceState.Created)
                _host.StartInstance(entry.InstanceId);
            else if (currentState.State == FxInstanceState.Paused)
                return;

            RefreshFrame(entry);
        }

        private void OnFrameAdvanced()
        {
            if (_disposed) return;
            foreach (PanelEntry entry in _panels.Values)
            {
                if (!_host.TryGetSnapshot(entry.InstanceId, out FxInstanceSnapshot? snapshot) ||
                    snapshot?.State != FxInstanceState.Running)
                    continue;
                RefreshFrame(entry);
            }
        }

        private void ForwardPointer(PanelEntry entry, MouseEventArgs e, bool pressed)
        {
            if (_disposed || !_panels.TryGetValue(entry.FenceId, out PanelEntry? current) || !ReferenceEquals(current, entry)) return;
            Point point = e.GetPosition(entry.Visual);
            _host.SetPointer(entry.InstanceId, point.X, point.Y, inside: true, pressed);
        }

        private void ApplyPlanDensity(PanelEntry entry, double density)
        {
            if (entry.AppliedDensity == density) return;
            if (_host.SetInstanceDensity(entry.InstanceId, density)) entry.AppliedDensity = density;
        }

        private void OnPerformanceChanged(PerformancePlan _)
        {
            if (_disposed) return;
            ApplyEffectiveFps();
            foreach (PanelEntry entry in _panels.Values.ToArray()) Synchronize(entry);
        }

        private void RefreshFrame(PanelEntry entry)
        {
            try
            {
                if (!_host.TryGetRenderFrame(entry.InstanceId, out FxRenderFrame? frame) || frame == null) return;
                entry.FrameBuffer[0] = frame;
                entry.Visual.SetFrames(entry.FrameBuffer);
            }
            catch (Exception ex)
            {
                Logger.Error($"Panel FX: no se pudo actualizar FenceId='{entry.FenceId}'.", ex);
            }
        }

        private void UnregisterEntry(string fenceId, PanelEntry entry)
        {
            _panels.Remove(fenceId);
            entry.Panel.ContentBorder.IsVisibleChanged -= entry.VisibilityHandler;
            entry.Visual.IsVisibleChanged -= entry.VisualVisibilityHandler;
            entry.Panel.ContentBorder.SizeChanged -= entry.SizeChangedHandler;
            entry.Visual.SizeChanged -= entry.VisualSizeChangedHandler;
            if (entry.PointerMoveHandler != null) entry.Panel.MainGrid.PreviewMouseMove -= entry.PointerMoveHandler;
            if (entry.PointerDownHandler != null) entry.Panel.MainGrid.PreviewMouseLeftButtonDown -= entry.PointerDownHandler;
            if (entry.PointerUpHandler != null) entry.Panel.MainGrid.PreviewMouseLeftButtonUp -= entry.PointerUpHandler;
            if (entry.PointerLeaveHandler != null) entry.Panel.MainGrid.MouseLeave -= entry.PointerLeaveHandler;
            entry.Panel.StateChanged -= entry.StateChangedHandler;
            entry.Visual.SetFrames(Array.Empty<FxRenderFrame>());
            entry.Visual.Visibility = Visibility.Collapsed;
            _host.DestroyInstance(entry.InstanceId);
            Logger.Info($"Panel FX: instancia {entry.InstanceId} destruida para FenceId='{fenceId}', panels={_panels.Count}.");
        }

        private static FxRecipe CreateDemoRecipe(string fenceId) => new()
        {
            Id = "panel-fx-development-demo",
            Name = "Panel FX — escena de desarrollo",
            Warmup = 0,
            Colors = { "#36D9FF", "#9B7BFF", "#FFD08A" },
            Layers =
            {
                new FxLayer
                {
                    Shape = FxShape.Dot, Region = FxRegion.Edges, Halo = true,
                    Rate = 8, Max = 32, SizeMin = 2.2, SizeMax = 4.5,
                    LifeMin = 4, LifeMax = 7, SpeedMin = 8, SpeedMax = 28,
                    Trail = 5, LinkDistance = 86, LinkAlpha = 0.24,
                    Wrap = true, AlphaMin = 0.55, AlphaMax = 0.9
                },
                new FxLayer
                {
                    Shape = FxShape.Glow, Region = FxRegion.Center,
                    Rate = 1.7, Max = 10, SizeMin = 9, SizeMax = 17,
                    LifeMin = 5, LifeMax = 8, SpeedMin = 2, SpeedMax = 9,
                    Turbulence = 5, Wrap = true, AlphaMin = 0.35, AlphaMax = 0.7
                },
                new FxLayer
                {
                    Shape = FxShape.Spark, Region = FxRegion.Area,
                    Rate = 1.4, Max = 8, SizeMin = 2, SizeMax = 3.5,
                    LifeMin = 1.6, LifeMax = 2.8, SpeedMin = 16, SpeedMax = 40,
                    Spin = 90, AlphaMin = 0.5, AlphaMax = 0.9
                }
            },
            Surfaces =
            {
                new FxSurface { Kind = FxSurfaceKind.Breath, Color = "#36D9FF", Alpha = 0.2, Width = 1.4, Speed = 0.8 },
                new FxSurface { Kind = FxSurfaceKind.FrameComet, Color = "#9B7BFF", Alpha = 0.42, Width = 1.6, Speed = 0.7 }
            }
        };

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_started)
            {
                _host.FrameAdvanced -= OnFrameAdvanced;
                PerformanceState.Changed -= OnPerformanceChanged;
                _started = false;
            }

            foreach (var pair in _panels.ToArray())
                UnregisterEntry(pair.Key, pair.Value);
        }

        private void EnsureStarted()
        {
            ThrowIfDisposed();
            if (!_started) throw new InvalidOperationException("El servicio Panel FX todavía no se ha iniciado.");
            Application.Current?.Dispatcher.VerifyAccess();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FxPanelEffectService));
        }

        private sealed class PanelEntry
        {
            public string FenceId { get; }
            public bool IsBorder { get; set; }
            public FencePanel Panel { get; }
            public FxRenderVisual Visual { get; }
            public string ConfigurationKey { get; }
            public FxInstanceId InstanceId { get; }
            public FxRenderFrame[] FrameBuffer { get; } = new FxRenderFrame[1];
            public double AppliedDensity { get; set; } = 1.0;
            public DependencyPropertyChangedEventHandler VisibilityHandler { get; set; } = null!;
            public DependencyPropertyChangedEventHandler VisualVisibilityHandler { get; set; } = null!;
            public SizeChangedEventHandler SizeChangedHandler { get; set; } = null!;
            public SizeChangedEventHandler VisualSizeChangedHandler { get; set; } = null!;
            public EventHandler StateChangedHandler { get; set; } = null!;
            public MouseEventHandler PointerMoveHandler { get; set; } = null!;
            public MouseButtonEventHandler PointerDownHandler { get; set; } = null!;
            public MouseButtonEventHandler PointerUpHandler { get; set; } = null!;
            public MouseEventHandler PointerLeaveHandler { get; set; } = null!;

            public PanelEntry(string fenceId, FencePanel panel, FxRenderVisual visual, string configurationKey, FxInstanceId instanceId)
            {
                FenceId = fenceId;
                Panel = panel;
                Visual = visual;
                ConfigurationKey = configurationKey;
                InstanceId = instanceId;
            }
        }
    }
}
