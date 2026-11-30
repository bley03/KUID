using System;
using System.Threading;
using System.Windows;
using KUID.Services;

namespace KUID
{
    public partial class App : Application
    {
        // ── Single-instance mutex ──────────────────────────────────────────────
        // Prevents two copies of the app running simultaneously.
        // Two copies = duplicate tray icons + layout corruption on exit.
        private static Mutex? _instanceMutex;
        private const string MutexName = "KUID_SingleInstance_Mutex";
        private FxRuntimeHostService? _fxRuntimeHost;
        private FxPanelEffectService? _fxPanelEffects;
        private FxDesktopEffectService? _fxDesktopEffects;

        internal FxRuntimeHostService? FxRuntimeHost => _fxRuntimeHost;
        internal FxPanelEffectService? FxPanelEffects => _fxPanelEffects;
        internal FxDesktopEffectService? FxDesktopEffects => _fxDesktopEffects;
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            // ── Single instance guard ──────────────────────────────────────────
            _instanceMutex = new Mutex(initiallyOwned: true, MutexName,
                                       out bool isNewInstance);

            if (!isNewInstance)
            {
                MessageBox.Show(
                    "KUID ya está en ejecución.\n\nBúscalo en la bandeja del sistema.",
                    "KUID",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                _instanceMutex.Dispose();
                Shutdown();
                return;
            }

            // ── Global exception handlers ──────────────────────────────────────
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                Logger.Error("Excepción en una tarea en segundo plano sin observar.", args.Exception);
                args.SetObserved();
            };

            // ── Diagnóstico ──────────────────────────────────────────────────────
            // Un error reportado por un usuario ahora se puede diagnosticar sin
            // pedirle capturas de pantalla: queda registrado en disco.
            Logger.CleanupOldLogs();
            Logger.Info("KUID iniciado (versión " + UpdateService.CurrentVersion + ").");
            Logger.Info(DiagnosticsService.OneLineSummary());

            // ── Pantalla de carga ───────────────────────────────────────────────
            // Corre en su propio hilo: el logo sigue animándose aunque este hilo esté ocupado creando los paneles.
            var splash = ShouldShowSplash() ? Views.StartupSplash.Start() : null;

            try
            {
                splash?.SetStatus("Preparando el entorno…", 0.12);

                // ── Integración visual con Windows 11 ───────────────────────────
                // Sincroniza todos los controles con el color de acento real del
                // sistema operativo del usuario, en lugar de un azul fijo de fábrica.
                AccentColorService.ApplySystemAccent();

                // Inicializar el host antes de crear los Fence: cada Fence registra su instancia al cargarse.
                _fxRuntimeHost = new FxRuntimeHostService(FxRuntimeHostService.UncappedFramesPerSecond);
                _fxRuntimeHost.Start();
                _fxPanelEffects = new FxPanelEffectService(_fxRuntimeHost);
                _fxPanelEffects.Start();

                // ── Initialize ─────────────────────────────────────────────────
                splash?.SetStatus("Cargando tus paneles…", 0.35);
                FenceManager.Instance.Initialize();
                _fxPanelEffects?.ApplyFpsCap(FenceManager.Instance.Settings.AnimationFpsCap);   // «Límite de FPS» guardado
                PrepareStoreState();

                splash?.SetStatus("Aplicando temas y animaciones…", 0.8);
                MemoryTrimmer.Start();
                DecorManager.Instance.Load();

                // Desktop FX utiliza el mismo Runtime/ciclo de actualización que Panel FX; está desactivado por defecto.
                _fxDesktopEffects = new FxDesktopEffectService(_fxRuntimeHost);
                _fxDesktopEffects.Start(FenceManager.Instance.Settings);

            }
            finally
            {
                // Pase lo que pase en la carga, la pantalla se cierra (con salida animada).
                splash?.Complete();
            }
        }

        /// <summary>
        /// La tienda guarda sus efectos instalados aparte de la carpeta Mods. Importa los «tienda_*.kuid» que dejaron
        /// versiones anteriores y marca como instalados los efectos que algún panel ya usa, para no perderlos de Temas.
        /// </summary>
        private static void PrepareStoreState()
        {
            try
            {
                int imported = StoreCatalog.MigrateLegacyModFiles(Views.FencePanel.ModsFolderPath, StoreState.Default);
                var themes = new System.Collections.Generic.List<string?>();
                foreach (var fence in FenceManager.Instance.Fences) themes.Add(fence.AnimationTheme);
                int inUse = StoreCatalog.InstallThemesInUse(themes, StoreState.Default);
                if (imported + inUse > 0)
                    Logger.Info($"Tienda: {imported} efecto(s) importados desde Mods y {inUse} en uso marcados como instalados.");
            }
            catch (Exception err) { Logger.Warn("No se pudo preparar el estado de la tienda.", err); }
        }

        /// <summary>Lee solo el ajuste «mostrar pantalla de carga» antes de inicializar nada. Ante cualquier fallo, se muestra.</summary>
        private static bool ShouldShowSplash()
        {
            try { return StorageService.LoadSettings().ShowSplash; }
            catch (Exception err) { Logger.Debug("No se pudo leer el ajuste de la pantalla de carga", err); return true; }
        }

        private void OnDispatcherUnhandledException(object sender,
            System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            Logger.Error("Excepción no controlada en la interfaz.", e.Exception);

            // Try emergency save before showing the error
            try { FenceManager.Instance.SaveLayout(force: true); } catch (System.Exception err) { Logger.Error("Falló el guardado de emergencia", err); }

            MessageBox.Show(
                $"Error inesperado:\n\n{e.Exception.Message}\n\n" +
                $"Tu layout ha sido guardado automáticamente.\n" +
                $"Detalles registrados en: {Logger.LogFolderPath}",
                "KUID — Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            e.Handled = true;
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var ex = e.ExceptionObject as Exception;
            Logger.Error("Excepción crítica no controlada.", ex);

            try { FenceManager.Instance.SaveLayout(force: true); } catch (System.Exception err) { Logger.Error("Falló el guardado de emergencia", err); }

            MessageBox.Show(
                $"Error crítico:\n\n{ex?.Message}\n\n" +
                $"Tu layout ha sido guardado automáticamente.\n" +
                $"Detalles registrados en: {Logger.LogFolderPath}",
                "KUID — Error Crítico",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        private void Application_Exit(object sender, ExitEventArgs e)
        {
            try { _fxDesktopEffects?.Dispose(); }
            catch (Exception err) { Logger.Error("No se pudo liberar Desktop FX al cerrar KUID.", err); }
            _fxDesktopEffects = null;
            try { _fxPanelEffects?.Dispose(); }
            catch (Exception err) { Logger.Error("No se pudo liberar Panel FX al cerrar KUID.", err); }
            _fxPanelEffects = null;
            _fxRuntimeHost?.Dispose();
            _fxRuntimeHost = null;
            Logger.Info("KUID cerrado normalmente.");
            DecorManager.Instance.Flush();

            // Release mutex so the next launch can acquire it
            try
            {
                if (_instanceMutex != null && _instanceMutex.WaitOne(0))
                    _instanceMutex.ReleaseMutex();
                _instanceMutex?.Dispose();
            }
            catch (System.Exception err) { Logger.Warn("No se pudo liberar el mutex de instancia única", err); }
        }

    }
}
