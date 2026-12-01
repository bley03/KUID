using System.IO;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using KUID.Models;
using KUID.Views;
using Microsoft.Win32;

// Resolve WinForms vs WPF conflict
using Application = System.Windows.Application;

namespace KUID.Services
{
    /// <summary>
    /// Singleton that owns all FencePanel instances, the system-tray icon,
    /// and the auto-save timer.
    /// </summary>
    public class FenceManager
    {
        // ── Singleton ──────────────────────────────────────────────────────────
        private static FenceManager? _instance;
        public static FenceManager Instance => _instance ??= new FenceManager();
        private FenceManager() { }

        // ── State ──────────────────────────────────────────────────────────────
        public List<FencePanel> Fences { get; } = new();
        public List<FenceTabGroup> TabGroups { get; } = new();
        private AppSettings _settings = new();
        public AppSettings Settings => _settings;

        private NotifyIcon? _trayIcon;
        private System.Threading.Timer? _autoSaveTimer;
        private System.Threading.Timer? _saveDebounceTimer;   // coalesces rapid SaveLayout calls
        private bool _isExiting = false;  // guards against SaveLayout during shutdown
        private int  _consecutiveSaveFailures;   // avisa al usuario si el guardado falla de forma repetida

        // ── Escritura a disco fuera del hilo de interfaz ──────────────────────
        // El hilo de UI solo serializa (copia inmutable) y entrega; el hilo de escritura hace lo lento
        // (copia de seguridad, fsync, verificación, reemplazo). Si llegan varias entregas seguidas
        // solo se escribe la última. Ver LatestWinsWriter.
        private sealed record LayoutSnapshot(string LayoutJson, string? GroupsJson, bool HasContent);
        private sealed record SettingsSnapshot(string Json, bool StartWithWindows);

        private LatestWinsWriter<LayoutSnapshot>?   _layoutWriter;
        private LatestWinsWriter<SettingsSnapshot>? _settingsWriter;
        private System.Windows.Threading.DispatcherTimer? _settingsDebounce;
        private bool? _lastAppliedStartWithWindows;   // solo se toca desde el hilo de escritura
        private volatile bool _lastSaveSucceeded = true;
        private const int SettingsDebounceMs = 400;
        private static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(5);

        // Red de seguridad: paneles eliminados durante esta sesión (se pueden restaurar desde la bandeja).
        private readonly RecentlyClosedStack<FenceData> _recentlyDeleted = new RecentlyClosedStack<FenceData>(10);

        private SearchDialog? _searchDialog;

        private LatestWinsWriter<LayoutSnapshot> LayoutWriter =>
            _layoutWriter ??= new LatestWinsWriter<LayoutSnapshot>("layout-writer", WriteLayoutSnapshot, OnLayoutWriteCompleted);

        private LatestWinsWriter<SettingsSnapshot> SettingsWriter =>
            _settingsWriter ??= new LatestWinsWriter<SettingsSnapshot>("settings-writer", WriteSettingsSnapshot);

        /// <summary>Resultado del último guardado del layout (true si no hubo ninguno aún).</summary>
        public bool LastSaveSucceeded => _lastSaveSucceeded;
        private const int SaveDebounceMs = 300;               // wait 300ms of inactivity before writing

        // ── Initialize ─────────────────────────────────────────────────────────
        public void Initialize()
        {
            _settings = StorageService.LoadSettings();
            CreateTrayIcon();

            // Perfil de rendimiento (Fase 5): debe fijarse ANTES de cargar paneles para que nazcan con el plan correcto.
            PerformanceState.Changed += OnPerformanceChanged;
            PerformanceCoordinator.Instance.Start(() => _settings);

            LoadLayout();
            StartAutoSave();
            PeekService.Instance.Start();
            WindowsIntegrationService.Instance.Start();
            WindowsIntegrationService.Instance.ThemeChanged += OnSystemThemeChanged;
            if (PerformanceState.Current.LiveDesktopWatching)
                DesktopWatcherService.Instance.Start();

            // Reinicio de Explorer, cambios de pantalla/resolución, suspensión, bloqueo de sesión…
            DesktopEnvironmentWatcher.Instance.EnvironmentChanged += OnDesktopEnvironmentChanged;
            DesktopEnvironmentWatcher.Instance.Start();

            // Comprobación de actualizaciones en segundo plano (no bloquea el arranque).
            _ = RunStartupUpdateCheckAsync();
        }

        // ── Actualizaciones automáticas ───────────────────────────────────────
        private async Task RunStartupUpdateCheckAsync()
        {
            try
            {
                if (!_settings.AutoCheckUpdates) return;
                if (!PerformanceState.Current.UpdateChecks) return;   // Gaming / Ahorro: sin red en segundo plano

                bool dueForCheck = (DateTime.UtcNow - _settings.LastUpdateCheckUtc) > TimeSpan.FromHours(24);
                if (!dueForCheck) return;

                // Da tiempo a que la app termine de cargar antes de tocar la red.
                await Task.Delay(TimeSpan.FromSeconds(5));
                if (!PerformanceState.Current.UpdateChecks) return;   // el perfil pudo cambiar durante la espera

                UpdateManifest? manifest = await UpdateService.CheckAsync();

                _settings.LastUpdateCheckUtc = DateTime.UtcNow;
                SaveSettings();

                if (manifest == null) return;

                Application.Current?.Dispatcher.Invoke(() =>
                {
                    if (PerformanceState.Current.TrayNotifications)
                        _trayIcon?.ShowBalloonTip(
                        8000, "KUID",
                        $"Hay una nueva versión disponible: {manifest.Version}. Haz clic aquí para actualizar.",
                        ToolTipIcon.Info);
                });

                void OnBalloonClick(object? s, EventArgs args)
                {
                    Application.Current?.Dispatcher.Invoke(() => OpenUpdateWindow(manifest));
                    if (_trayIcon != null) _trayIcon.BalloonTipClicked -= OnBalloonClick;
                }

                if (_trayIcon != null)
                    _trayIcon.BalloonTipClicked += OnBalloonClick;
            }
            catch (Exception ex)
            {
                Logger.Warn("Error en la comprobación automática de actualizaciones.", ex);
            }
        }

        public void OpenUpdateWindow(UpdateManifest? manifest = null)
        {
            var win = new UpdateWindow(manifest);
            win.ShowDialog();
        }

        // ── Tray Icon ──────────────────────────────────────────────────────────
        private Action? _refreshPeekMenuItem;

        private void CreateTrayIcon()
        {
            // Load custom app icon from embedded resource
            System.Drawing.Icon appIcon;
            try
            {
                var uri = new Uri("pack://application:,,,/KUID.ico");
                using var stream = System.Windows.Application.GetResourceStream(uri)?.Stream;
                appIcon = stream != null
                    ? new System.Drawing.Icon(stream)
                    : System.Drawing.SystemIcons.Application;
            }
            catch (System.Exception err) { Logger.Warn("No se pudo cargar el icono de la bandeja", err); appIcon = System.Drawing.SystemIcons.Application; }

            _trayIcon = new NotifyIcon
            {
                Icon = appIcon,
                Text = "KUID",
                Visible = true
            };

            var menu = new ContextMenuStrip();

            var newItem = new ToolStripMenuItem("➕  Nuevo Fence");
            newItem.Click += (_, _) => System.Windows.Application.Current.Dispatcher.Invoke(new Action(() => CreateFence()));

            var portalItem = new ToolStripMenuItem("📁  Nuevo Portal de Carpeta...");
            portalItem.Click += (_, _) => System.Windows.Application.Current.Dispatcher.Invoke(new Action(() => CreateFolderPortal()));

            var restoreItem = new ToolStripMenuItem("↩  Restaurar panel eliminado") { Enabled = false };
            restoreItem.Click += (_, _) =>
                System.Windows.Application.Current.Dispatcher.Invoke(new Action(() => RestoreLastDeletedFence()));
            menu.Opening += (_, _) => _refreshPeekMenuItem?.Invoke();
            menu.Opening += (_, _) =>
            {
                int n = _recentlyDeleted.Count;
                restoreItem.Enabled = n > 0;
                restoreItem.Text = n > 0 ? $"↩  Restaurar panel eliminado ({n})" : "↩  Restaurar panel eliminado";
            };

            var organizeItem = new ToolStripMenuItem("🧹  Organizar Escritorio Ahora");
            organizeItem.Click += (_, _) => System.Windows.Application.Current.Dispatcher.Invoke(new Action(() => OrganizeDesktopNow()));

            var saveItem = new ToolStripMenuItem("💾  Guardar Layout");
            saveItem.Click += (_, _) =>
            {
                bool ok = SaveLayoutNow();
                if (ok) StorageService.CreateBackup(force: true);
                _trayIcon?.ShowBalloonTip(2500, "KUID",
                    ok ? "Layout guardado." : "No se pudo guardar el layout. Revisa el registro de errores.",
                    ok ? ToolTipIcon.Info : ToolTipIcon.Error);
            };

            // Antes era un rótulo deshabilitado con «Win+Espacio» que no hacía nada. Ahora funciona: muestra los paneles unos
            // segundos y enseña el atajo vigente (se cambia en Configuración → Peek y Atajos).
            var peekItem = new ToolStripMenuItem("👁  Mostrar paneles (Peek)");
            peekItem.Click += (_, _) => PeekService.Instance.PeekBriefly();
            _refreshPeekMenuItem = () =>
            {
                peekItem.Enabled = _settings.PeekEnabled;
                peekItem.ShortcutKeyDisplayString = PeekHotkey.ResolveOrDefault(_settings.PeekHotkey).Display();
            };

            var searchItem = new ToolStripMenuItem("🔍  Buscar Acceso Directo");
            searchItem.Click += (_, _) =>
                System.Windows.Application.Current.Dispatcher.Invoke(OpenSearch);

            var settingsItem = new ToolStripMenuItem("⚙️  Configuración Global");
            settingsItem.Click += (_, _) =>
                System.Windows.Application.Current.Dispatcher.Invoke(OpenGlobalSettings);

            var exportItem = new ToolStripMenuItem("📤  Exportar Layout...");
            exportItem.Click += (_, _) =>
                System.Windows.Application.Current.Dispatcher.Invoke(ExportLayout);

            var importItem = new ToolStripMenuItem("📥  Importar Layout...");
            importItem.Click += (_, _) =>
                System.Windows.Application.Current.Dispatcher.Invoke(ImportLayout);

            var guideItem = new ToolStripMenuItem("📖  Guía de inicio");
            guideItem.Click += (_, _) =>
                System.Windows.Application.Current.Dispatcher.Invoke(Views.OnboardingWindow.ShowGuide);

            var updateItem = new ToolStripMenuItem("🔄  Buscar Actualizaciones");
            updateItem.Click += (_, _) =>
                System.Windows.Application.Current.Dispatcher.Invoke(() => OpenUpdateWindow());

            // ── Rendimiento (Fase 5): estado y cambio rápido de perfil ──
            var perfItem     = new ToolStripMenuItem("🎮  Rendimiento");
            var perfStatus   = new ToolStripMenuItem("") { Enabled = false };
            var perfBalanced = new ToolStripMenuItem("Equilibrado (Gaming automático)");
            var perfGaming   = new ToolStripMenuItem("Gaming (siempre)");
            var perfSaver    = new ToolStripMenuItem("Ahorro de recursos");
            perfBalanced.Click += (_, _) => System.Windows.Application.Current.Dispatcher.Invoke(
                new Action(() => SetPerformanceProfile(PerformanceProfile.Balanced)));
            perfGaming.Click += (_, _) => System.Windows.Application.Current.Dispatcher.Invoke(
                new Action(() => SetPerformanceProfile(PerformanceProfile.Gaming)));
            perfSaver.Click += (_, _) => System.Windows.Application.Current.Dispatcher.Invoke(
                new Action(() => SetPerformanceProfile(PerformanceProfile.PowerSaver)));
            perfItem.DropDownItems.AddRange(new ToolStripItem[]
                { perfStatus, new ToolStripSeparator(), perfBalanced, perfGaming, perfSaver });
            menu.Opening += (_, _) =>
            {
                var selected = PerformancePolicy.Sanitize(_settings.PerformanceProfile);
                perfBalanced.Checked = selected == PerformanceProfile.Balanced;
                perfGaming.Checked   = selected == PerformanceProfile.Gaming;
                perfSaver.Checked    = selected == PerformanceProfile.PowerSaver;
                perfStatus.Text      = PerformanceCoordinator.Instance.DescribeStatus(_settings);
            };

            var exitItem = new ToolStripMenuItem("🚪  Salir");
            exitItem.Click += (_, _) => ExitApplication();

            menu.Items.Add(newItem);
            menu.Items.Add(portalItem);
            menu.Items.Add(restoreItem);
            menu.Items.Add(organizeItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(saveItem);
            menu.Items.Add(peekItem);
            menu.Items.Add(searchItem);
            menu.Items.Add(perfItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(settingsItem);
            menu.Items.Add(exportItem);
            menu.Items.Add(importItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(guideItem);
            menu.Items.Add(updateItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (_, _) =>
                System.Windows.Application.Current.Dispatcher.Invoke(OpenGlobalSettings);
        }

        // ── Rendimiento (Fase 5) ───────────────────────────────────────────────
        /// <summary>Cambia el perfil elegido, lo guarda y lo aplica al instante.</summary>
        public void SetPerformanceProfile(PerformanceProfile profile)
        {
            _settings.PerformanceProfile = profile;
            SaveSettings();
            PerformanceCoordinator.Instance.Refresh();
        }

        /// <summary>El plan vigente cambió: el icono de la bandeja lo indica.</summary>
        private void OnPerformanceChanged(PerformancePlan plan)
        {
            if (_trayIcon == null) return;
            _trayIcon.Text = plan.Profile switch
            {
                PerformanceProfile.Gaming     => "KUID — Gaming",
                PerformanceProfile.PowerSaver => "KUID — Ahorro",
                _                             => "KUID"
            };
        }

        // ── Folder Portals & Desktop Organization (Fences 6) ──────────────────
        public FencePanel? CreateFolderPortal(string? initialPath = null)
        {
            string? folderPath = initialPath;
            if (string.IsNullOrWhiteSpace(folderPath) || !System.IO.Directory.Exists(folderPath))
            {
                using var dlg = new FolderBrowserDialog
                {
                    Description = "Selecciona una carpeta para crear un Portal en vivo (Fences 6)",
                    UseDescriptionForTitle = true,
                    ShowNewFolderButton = true
                };
                if (dlg.ShowDialog() != DialogResult.OK || !System.IO.Directory.Exists(dlg.SelectedPath))
                    return null;
                folderPath = dlg.SelectedPath;
            }

            string title = System.IO.Path.GetFileName(folderPath) ?? folderPath;
            if (string.IsNullOrWhiteSpace(title)) title = "Portal";

            var panel = CreateFence(title: title);
            panel.SetupFolderPortal(folderPath!);
            SaveLayout(force: true);
            return panel;
        }

        public void OrganizeDesktopNow()
        {
            int count = DesktopWatcherService.Instance.OrganizeCurrentDesktop();
            if (count > 0)
            {
                _trayIcon?.ShowBalloonTip(4000, "KUID — Organización Completa",
                    $"Se han organizado {count} archivos del escritorio en sus respectivos Fences.",
                    ToolTipIcon.Info);
                SaveLayout(force: true);
            }
            else
            {
                _trayIcon?.ShowBalloonTip(3000, "KUID",
                    "No se encontraron nuevos archivos pendientes de organizar en el escritorio.",
                    ToolTipIcon.Info);
            }
        }

        // ── Fence Creation ─────────────────────────────────────────────────────
        public FencePanel CreateFence(string title = "Nuevo Fence",
                                      double? x = null, double? y = null,
                                      double? w = null, double? h = null)
        {
            double cx = x ?? 120 + Fences.Count * 40;
            double cy = y ?? 120 + Fences.Count * 30;

            // Un panel nuevo nace con el estilo de los existentes (o con los valores por defecto).
            var existing = SnapshotExistingFenceData();
            var style = ResolveStyleForNewFence(existing);

            var data = new FenceData
            {
                Title = title,
                X = cx,
                Y = cy,
                Width  = w ?? style.Width,     // un tamaño pedido explícitamente siempre manda
                Height = h ?? style.Height,
                Opacity = style.Opacity,
                BackgroundColor = style.BackgroundColor,
                BorderColor = style.BorderColor,
                TitleColor = style.TitleColor,
                Mode = style.Mode,
                IconSize = style.IconSize,
                ShowTitle = style.ShowTitle,
            };
            ApplyLookDefaults(data);
            FenceEffectInheritance.Apply(data, existing);

            return CreateFenceFromData(data);
        }

        /// <summary>
        /// Estilo para un panel nuevo: el más común entre los paneles actuales si la opción está activa
        /// y hay alguno; si no, los valores por defecto de siempre.
        /// </summary>
        private FenceStyle ResolveStyleForNewFence(List<FenceData> snapshots)
        {
            if (_settings.InheritStyleForNewFences && snapshots.Count > 0)
            {
                var inherited = FenceStyleInheritance.DominantStyle(snapshots);
                if (inherited != null) return inherited;
            }

            return FenceStyle.FromSettings(_settings);
        }

        private List<FenceData> SnapshotExistingFenceData()
        {
            var snapshots = new List<FenceData>(Fences.Count);
            foreach (var fence in Fences)
            {
                try { snapshots.Add(fence.GetFenceData()); }
                catch (System.Exception err) { Logger.Warn("No se pudo leer la configuración de un Fence (¿cerrándose?).", err); }
            }
            return snapshots;
        }

        /// <summary>Un panel nuevo nace con el aspecto por defecto de Configuración Global (alineación, etiquetas, borde y título).</summary>
        private void ApplyLookDefaults(FenceData d)
        {
            var s = _settings;
            d.IconAlign      = FenceLook.NormH(s.DefaultIconAlign);
            d.IconVAlign     = FenceLook.NormV(s.DefaultIconVAlign);
            d.LabelMode      = FenceLook.NormLabel(s.DefaultLabelMode);
            d.BorderWidth    = FenceLook.ClampBorder(s.DefaultBorderWidth);
            d.CornerRadius   = FenceLook.ClampRadius(s.DefaultCornerRadius);
            d.TitleAlign     = FenceLook.NormH(s.DefaultTitleAlign);
            d.TitleFontSize  = FenceLook.ClampTitleSize(s.DefaultTitleFontSize);
            d.TitleWeight    = FenceLook.NormWeight(s.DefaultTitleWeight);
            d.TitleFont      = FenceLook.NormFont(s.DefaultTitleFont);
            d.LabelFont      = FenceLook.NormFont(s.DefaultLabelFont);
            d.TitleTextColor = AnimationThemes.NormalizeColor(s.DefaultTitleTextColor);
            d.ShowAccentBar  = s.DefaultShowAccentBar;
            d.ShowScrollBar  = s.DefaultShowScrollBar;
            d.SkinFile       = SkinStore.SafeName(s.DefaultSkinFile);
            d.SkinMode       = FenceLook.NormSkinMode(s.DefaultSkinMode);
            d.SkinSlice      = FenceLook.ClampSkinSlice(s.DefaultSkinSlice);
            d.SkinOpacity    = FenceLook.ClampSkinOpacity(s.DefaultSkinOpacity);
            d.SkinInFront    = s.DefaultSkinInFront;
            d.SkinZoom       = FenceLook.ClampSkinZoom(s.DefaultSkinZoom);
            d.SkinOffsetX    = FenceLook.ClampSkinOffset(s.DefaultSkinOffsetX);
            d.SkinOffsetY    = FenceLook.ClampSkinOffset(s.DefaultSkinOffsetY);
            d.SkinInset      = FenceLook.ClampSkinInset(s.DefaultSkinInset);
            d.SkinFlipH      = s.DefaultSkinFlipH;
        }

        private FencePanel CreateFenceFromData(FenceData data)
        {
            var fence = new FencePanel(data);

            // Apply current global button visibility settings
            var s = Settings;
            fence.ApplyButtonVisibility(s.ShowLockButton, s.ShowPinButton,
                                        s.ShowCollapseButton, s.ShowSettingsButton,
                                        s.ShowDeleteButton);

            fence.Closed += (_, _) =>
            {
                Fences.Remove(fence);
                if (!_isExiting) SaveLayout();  // don't overwrite during shutdown
            };

            Fences.Add(fence);
            fence.Show();
            SaveLayout();
            return fence;
        }

        public void RemoveFence(FencePanel fence)
        {
            if (!Fences.Contains(fence)) return;
            Fences.Remove(fence);
            fence.Close();
            SaveLayout();
        }

        // ── Tab Group management ───────────────────────────────────────────────
        /// <summary>
        /// Creates a standalone FencePanel from data that was previously a tab.
        /// Called when a tab is dragged out of a FenceTabGroup.
        /// </summary>
        public FencePanel CreateFenceFromTabData(FenceData data)
        {
            return CreateFenceFromData(data);
        }

        /// <summary>
        /// Removes a FenceTabGroup from the tracked list (does NOT close the window).
        /// Called from FenceTabGroup.OnClosed and DeleteGroup so the list stays in sync.
        /// </summary>
        public void RemoveTabGroup(FenceTabGroup group)
        {
            if (!TabGroups.Contains(group)) return;
            TabGroups.Remove(group);
            if (!_isExiting) SaveLayout();
        }

        /// <summary>
        /// Dissolves a FenceTabGroup that has only one tab left:
        /// closes the group window and converts the remaining tab into a standalone FencePanel.
        /// </summary>
        public void DissolveTabGroup(FenceTabGroup group, FenceData remainingTab)
        {
            TabGroups.Remove(group);
            group.Close();

            // Position the new standalone fence where the group was
            remainingTab.X = group.Left;
            remainingTab.Y = group.Top;
            remainingTab.Width = group.Width;
            remainingTab.Height = group.Height;

            CreateFenceFromData(remainingTab);
        }

        /// <summary>Creates and registers a new FenceTabGroup from saved data.</summary>
        public FenceTabGroup CreateTabGroup(TabGroupData data)
        {
            var group = new FenceTabGroup(data);
            group.Closed += (_, _) => RemoveTabGroup(group);
            TabGroups.Add(group);
            group.Show();
            SaveLayout();
            return group;
        }

        // ── Layout Persistence ─────────────────────────────────────────────────
        /// <summary>
        /// Schedules a save 800ms after the last call.
        /// Rapid calls (resize, drag) collapse into a single write.
        /// Pass force:true to write immediately (e.g. on exit or explicit save).
        /// </summary>
        public void SaveLayout(bool force = false)
        {
            if (_isExiting) return;

            if (force)
            {
                _saveDebounceTimer?.Change(
                    System.Threading.Timeout.Infinite,
                    System.Threading.Timeout.Infinite);

                // If called from a background thread, marshal to UI thread
                if (Application.Current?.Dispatcher.CheckAccess() == false)
                    Application.Current.Dispatcher.Invoke((Action)DoSaveLayout);
                else
                    DoSaveLayout();
                return;
            }

            // Reset debounce window — explicit Action cast avoids "Parameter count mismatch"
            _saveDebounceTimer ??= new System.Threading.Timer(
                _ => Application.Current?.Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Normal, (Action)DoSaveLayout),
                null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);

            _saveDebounceTimer.Change(SaveDebounceMs, System.Threading.Timeout.Infinite);
        }

        private void DoSaveLayout()
        {
            if (_isExiting) return;

            // Snapshot fence data — must be on UI thread
            // (called via Dispatcher.Invoke so this is safe)
            var data = new List<FenceData>();
            foreach (var f in Fences)
            {
                try { data.Add(f.GetFenceData()); }
                catch (System.Exception err) { Logger.Warn("Se omitió un fence al guardar (¿cerrándose?)", err); }
            }

            var groupData = new List<TabGroupData>();
            foreach (var g in TabGroups)
            {
                try { groupData.Add(g.GetGroupData()); }
                catch (System.Exception err) { Logger.Warn("Se omitió un grupo de pestañas al guardar (¿cerrándose?)", err); }
            }

            // Se serializa AQUÍ (hilo de UI, microsegundos) para entregar al hilo de escritura una copia
            // inmutable: sin carreras con los objetos vivos de los paneles. Todo lo lento ocurre allí.
            try
            {
                string layoutJson = Newtonsoft.Json.JsonConvert.SerializeObject(data, Newtonsoft.Json.Formatting.Indented);
                string groupsJson = Newtonsoft.Json.JsonConvert.SerializeObject(groupData, Newtonsoft.Json.Formatting.Indented);
                bool hasContent = data.Count > 0 || groupData.Count > 0;

                LayoutWriter.Submit(new LayoutSnapshot(layoutJson, groupsJson, hasContent));
            }
            catch (System.Exception err)
            {
                Logger.Error("No se pudo preparar el guardado del layout.", err);
                _lastSaveSucceeded = false;
                RegisterSaveResult(false);
            }
        }

        /// <summary>Corre en el hilo de escritura.</summary>
        private bool WriteLayoutSnapshot(LayoutSnapshot snapshot)
        {
            StorageService.CreateBackup();   // limitado a 1 cada 10 min y solo si hubo cambios
            return StorageService.SaveLayoutSerialized(snapshot.LayoutJson, snapshot.GroupsJson, snapshot.HasContent);
        }

        /// <summary>Corre en el hilo de escritura: publica el resultado y avisa a la UI.</summary>
        private void OnLayoutWriteCompleted(LayoutSnapshot snapshot, bool ok)
        {
            _lastSaveSucceeded = ok;   // visible de inmediato para SaveLayoutNow()
            Application.Current?.Dispatcher.BeginInvoke(new Action(() => RegisterSaveResult(ok)));
        }

        /// <summary>Hilo de UI: cuenta fallos seguidos y avisa una vez si el guardado no funciona.</summary>
        private void RegisterSaveResult(bool saved)
        {
            if (saved)
            {
                _consecutiveSaveFailures = 0;
                return;
            }

            if (++_consecutiveSaveFailures == 3)
            {
                // Un fallo aislado puede ser un bloqueo momentáneo; tres seguidos no: se avisa
                // una vez para que el usuario no crea que su organización está a salvo.
                Logger.Error("El guardado del layout falló 3 veces seguidas.");
                _trayIcon?.ShowBalloonTip(5000, "KUID",
                    "No se está pudiendo guardar tu organización. Revisa el espacio en disco y los permisos de la carpeta de datos.",
                    ToolTipIcon.Error);
            }
        }

        /// <summary>
        /// Guarda YA y espera a que el disco lo confirme: para salir, exportar, importar o el
        /// «Guardar layout» del menú. Devuelve true si se guardó bien.
        /// </summary>
        public bool SaveLayoutNow()
        {
            SaveLayout(force: true);

            bool flushed = _layoutWriter?.Flush(FlushTimeout) ?? true;
            if (!flushed) Logger.Warn("El guardado del layout no terminó a tiempo.");

            return flushed && LastSaveSucceeded;
        }

        private void LoadLayout()
        {
            var (list, error) = StorageService.LoadLayout();

            if (!string.IsNullOrEmpty(error))
            {
                System.Windows.MessageBox.Show(
                    $"Aviso al cargar el layout:\n{error}",
                    "KUID — Restauración",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
            }

            if (list != null)
            {
                foreach (var data in list)
                {
                    // La posición se resuelve contra los monitores ACTUALES tras mostrar el panel
                    // (PlacementService). Ya no se fuerza X,Y >= 0: eso destruía las posiciones en
                    // monitores situados a la izquierda o encima del principal.
                    var fence = new FencePanel(data);
                    var s = Settings;
                    fence.ApplyButtonVisibility(s.ShowLockButton, s.ShowPinButton,
                                                s.ShowCollapseButton, s.ShowSettingsButton,
                                                s.ShowDeleteButton);
                    fence.Closed += (_, _) =>
                    {
                        Fences.Remove(fence);
                        if (!_isExiting) SaveLayout();
                    };
                    Fences.Add(fence);
                    fence.Show();
                    PlacementService.Instance.RestoreOnLoad(fence, data.Placement);
                }
            }

            // Restore tab groups
            var (tabGroups, _) = StorageService.LoadTabGroups();
            if (tabGroups != null)
            {
                foreach (var tgData in tabGroups)
                {
                    var group = CreateTabGroup(tgData);
                    PlacementService.Instance.RestoreOnLoad(group, tgData.Placement);
                }
            }

            if ((list == null || list.Count == 0) && (tabGroups == null || tabGroups.Count == 0) && !_settings.OnboardingSeen)
            {
                // First launch — show onboarding (cuando la pantalla de carga ya se haya cerrado, para que no se solapen)
                Application.Current?.Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => Views.StartupSplash.RunWhenClosed(Views.OnboardingWindow.ShowGuide)));
                return;
            }
        }

        // ── Settings ───────────────────────────────────────────────────────────
        /// <summary>
        /// Pide guardar los ajustes. Se agrupan los cambios (400 ms sin actividad) y la escritura se hace
        /// en el hilo de escritura: arrastrar un slider ya no escribe el disco en cada movimiento.
        /// Seguro desde cualquier hilo.
        /// </summary>
        public void SaveSettings()
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return;

            if (!dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(SaveSettings));
                return;
            }

            if (_isExiting) return;

            _settingsDebounce ??= CreateSettingsDebounceTimer();
            _settingsDebounce.Stop();    // reinicia la espera
            _settingsDebounce.Start();
        }

        private System.Windows.Threading.DispatcherTimer CreateSettingsDebounceTimer()
        {
            // Prioridad Normal: con Background el temporizador puede no dispararse nunca si la UI está
            // ocupada (animaciones, partículas, arrastres) y el cambio tardaba en llegar al disco.
            var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(SettingsDebounceMs)
            };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                SubmitSettings();
            };
            return timer;
        }

        /// <summary>Hilo de UI: serializa los ajustes y los entrega al hilo de escritura.</summary>
        private void SubmitSettings()
        {
            try
            {
                string json = Newtonsoft.Json.JsonConvert.SerializeObject(_settings, Newtonsoft.Json.Formatting.Indented);
                SettingsWriter.Submit(new SettingsSnapshot(json, _settings.StartWithWindows));
            }
            catch (System.Exception err)
            {
                Logger.Error("No se pudo preparar el guardado de los ajustes.", err);
            }
        }

        /// <summary>Guarda los ajustes YA y espera la confirmación del disco (al salir o al cerrar la ventana).</summary>
        public bool SaveSettingsNow()
        {
            _settingsDebounce?.Stop();
            SubmitSettings();

            bool flushed = _settingsWriter?.Flush(FlushTimeout) ?? true;
            if (!flushed) Logger.Warn("El guardado de los ajustes no terminó a tiempo.");
            return flushed;
        }

        /// <summary>Corre en el hilo de escritura.</summary>
        private bool WriteSettingsSnapshot(SettingsSnapshot snapshot)
        {
            bool ok = StorageService.SaveSettingsSerialized(snapshot.Json);

            // La clave de «Iniciar con Windows» solo se toca si el valor cambió (antes se reescribía
            // el registro en cada cambio de cualquier ajuste).
            if (_lastAppliedStartWithWindows != snapshot.StartWithWindows)
            {
                ApplyStartWithWindows(snapshot.StartWithWindows);
                _lastAppliedStartWithWindows = snapshot.StartWithWindows;
            }

            return ok;
        }

        private void ApplyStartWithWindows(bool enable)
        {
            try
            {
                const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
                using var reg = Registry.CurrentUser.OpenSubKey(key, true);
                if (reg == null) return;

                // Clean up old key name in case it exists
                reg.DeleteValue("KUID", throwOnMissingValue: false);

                if (enable)
                {
                    string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName;
                    reg.SetValue("KUID", $"\"{exe}\"");
                }
                else
                {
                    reg.DeleteValue("KUID", throwOnMissingValue: false);
                }
            }
            catch (System.Exception err) { Logger.Warn("No se pudo actualizar el inicio con Windows", err); }
        }

        // ── Auto-Save Timer ────────────────────────────────────────────────────
        private void StartAutoSave()
        {
            if (!_settings.AutoSave) return;
            int ms = Math.Max(10, _settings.AutoSaveInterval) * 1000;
            _autoSaveTimer = new System.Threading.Timer(_ =>
            {
                Application.Current?.Dispatcher.BeginInvoke(new Action(() => SaveLayout()));
            }, null, ms, ms);
        }

        public void RestartAutoSave()
        {
            _autoSaveTimer?.Dispose();
            _autoSaveTimer = null;
            if (_settings.AutoSave)
                StartAutoSave();
        }

        // ── Paneles eliminados: restaurar ──────────────────────────────────────
        /// <summary>Guarda una instantánea del panel que se acaba de eliminar.</summary>
        public void RememberDeleted(FenceData data) => _recentlyDeleted.Push(data);

        /// <summary>Recrea el último panel eliminado (con sus accesos, estilo y posición). Devuelve false si no hay ninguno.</summary>
        public bool RestoreLastDeletedFence()
        {
            var data = _recentlyDeleted.Pop();
            if (data == null) return false;

            try
            {
                var fence = CreateFenceFromData(data);
                PlacementService.Instance.RestoreOnLoad(fence, data.Placement);
                return true;
            }
            catch (System.Exception err)
            {
                Logger.Error("No se pudo restaurar el panel eliminado.", err);
                _recentlyDeleted.Push(data);   // no se pierde: se puede reintentar
                return false;
            }
        }

        // ── Dialogs ────────────────────────────────────────────────────────────
        private GlobalSettingsWindow? _globalSettings;

        /// <summary>
        /// Abre Configuración Global. Hay UNA sola ventana en toda la app: si ya está abierta (desde la bandeja,
        /// desde la tuerca de cualquier panel o desde la guía), se trae al frente en vez de abrir otra.
        /// </summary>
        public void OpenGlobalSettings()
        {
            if (_globalSettings != null)
            {
                try
                {
                    if (_globalSettings.WindowState == WindowState.Minimized)
                        _globalSettings.WindowState = WindowState.Normal;
                    _globalSettings.Topmost = true;      // se sube una vez y se suelta: otra app puede taparla después
                    _globalSettings.Activate();
                    _globalSettings.Topmost = false;
                    return;
                }
                catch (System.Exception err)
                {
                    Logger.Debug("La ventana de configuración anterior ya no es válida.", err);
                    _globalSettings = null;
                }
            }

            var win = new GlobalSettingsWindow { WindowStartupLocation = WindowStartupLocation.CenterScreen };
            win.Closed += (_, _) =>
            {
                if (ReferenceEquals(_globalSettings, win)) _globalSettings = null;
            };
            _globalSettings = win;
            win.Show();
            win.Activate();
        }

        private void OpenSearch()
        {
            // Una sola ventana de búsqueda: antes cada clic en el menú abría otra.
            if (_searchDialog != null)
            {
                try
                {
                    if (_searchDialog.WindowState == WindowState.Minimized)
                        _searchDialog.WindowState = WindowState.Normal;
                    _searchDialog.Activate();
                    return;
                }
                catch (System.Exception err)
                {
                    Logger.Debug("La ventana de búsqueda anterior ya no es válida.", err);
                    _searchDialog = null;
                }
            }

            var win = new SearchDialog();
            win.Closed += (_, _) =>
            {
                if (ReferenceEquals(_searchDialog, win)) _searchDialog = null;
            };
            _searchDialog = win;
            win.Show();
        }

        private void ExportLayout()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Exportar Layout",
                Filter = "JSON Files (*.json)|*.json",
                FileName = $"fences_backup_{DateTime.Now:yyyyMMdd}.json"
            };
            if (dlg.ShowDialog() == true)
            {
                SaveLayoutNow();   // se exporta el estado actual, no el último guardado
                if (StorageService.ExportLayout(dlg.FileName))
                {
                    System.Windows.MessageBox.Show(
                        $"Layout exportado correctamente:\n{dlg.FileName}",
                        "Exportar Layout", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    System.Windows.MessageBox.Show(
                        $"No se pudo exportar el layout a:\n{dlg.FileName}\n\nDetalles en: {Logger.LogFolderPath}",
                        "Exportar Layout", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ImportLayout()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Importar Layout",
                Filter = "JSON Files (*.json)|*.json"
            };
            if (dlg.ShowDialog() == true)
            {
                SaveLayoutNow();   // lo actual queda guardado (y respaldado) antes de reemplazarlo

                if (StorageService.ImportLayout(dlg.FileName))
                {
                    // Close all current fences and reload
                    foreach (var f in new List<FencePanel>(Fences)) f.Close();
                    Fences.Clear();
                    LoadLayout();
                    System.Windows.MessageBox.Show(
                        "Layout importado correctamente.", "Importar Layout",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    System.Windows.MessageBox.Show(
                        "Error al importar el layout.", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        // ── Default fence (onboarding) ────────────────────────────────────────
        /// <summary>Creates a starter fence centered on screen — called by OnboardingWindow.</summary>
        /// <summary>Tras saltar la guía sin paneles: un aviso de bandeja con el primer paso.</summary>
        public void ShowFirstPanelHint()
        {
            if (!PerformanceState.Current.TrayNotifications) return;
            _trayIcon?.ShowBalloonTip(6000, "KUID",
                "Para crear tu primer panel: clic derecho en este icono → Nuevo Fence.",
                ToolTipIcon.Info);
        }

        public void CreateDefaultFence()
        {
            var workArea = SystemParameters.WorkArea;
            var data = new FenceData
            {
                Title = "Mis Accesos",
                X = workArea.Left + (workArea.Width - 280) / 2,
                Y = workArea.Top  + (workArea.Height - 200) / 2,
                Width = 280,
                Height = 200,
                Mode = _settings.DefaultMode,
                IconSize = _settings.DefaultIconSize,
                BackgroundColor = _settings.DefaultBackground,
                Opacity = 0.92,
                Shortcuts = new System.Collections.Generic.List<ShortcutData>()
            };
            ApplyLookDefaults(data);

            Application.Current?.Dispatcher.Invoke(() =>
            {
                FenceEffectInheritance.Apply(data, SnapshotExistingFenceData());
                var fence = new Views.FencePanel(data);
                fence.Closed += (_, _) =>
                {
                    Fences.Remove(fence);
                    if (!_isExiting) SaveLayout();
                };
                Fences.Add(fence);
                fence.Show();
                SaveLayout();
            });
        }

        // ── Entorno del escritorio ─────────────────────────────────────────────
        /// <summary>
        /// Reacciona (ya con debounce y en el hilo de interfaz) a reinicio de Explorer, cambios de
        /// pantalla/resolución/DPI, reanudación y desbloqueo de sesión: reubica los paneles que hayan
        /// quedado fuera de lugar y los devuelve a la capa del escritorio. NO guarda el layout: las
        /// posiciones temporales no deben sustituir a las que eligió el usuario.
        /// </summary>
        private void OnDesktopEnvironmentChanged(string reasons)
        {
            if (_isExiting) return;

            Logger.Info($"El entorno del escritorio cambió ({reasons}); se reajustan los paneles.");

            var windows = new List<Window>(Fences.Count + TabGroups.Count);
            windows.AddRange(Fences);
            windows.AddRange(TabGroups);

            int moved = PlacementService.Instance.ReconcileAll(windows);
            if (moved > 0) Logger.Info($"{moved} panel(es) reubicados.");

            foreach (var fence in Fences.ToArray())
            {
                try { fence.ReassertDesktopLayer(); }
                catch (System.Exception err) { Logger.Warn("No se pudo reasentar un fence en la capa del escritorio.", err); }
            }

            foreach (var group in TabGroups.ToArray())
            {
                try { group.ReassertDesktopLayer(); }
                catch (System.Exception err) { Logger.Warn("No se pudo reasentar un grupo en la capa del escritorio.", err); }
            }
        }

        // ── System theme ──────────────────────────────────────────────────────
        private void OnSystemThemeChanged(bool isDark)
        {
            foreach (var fence in Fences)
                fence.ApplySystemTheme(isDark);
        }

        // ── Snapping ───────────────────────────────────────────────────────────
        //
        //  Fences 6-style professional snap engine.
        //
        //  Three snap sources evaluated per axis:
        //    1. Panel-to-panel alignment  (L↔L, T↔T, R↔R, B↔B)  → cyan guides
        //    2. Panel-to-panel coupling   (L↔R, T↔B, etc.)        → violet guides
        //    3. Screen-edge              (L↔left, T↔top, etc.)    → green guides
        //
        //  Cross-axis proximity gate: X snap only fires when panels share vertical
        //  range (±tol) and Y snap only fires when they share horizontal range.
        //  This eliminates both "flies to top" and "wrong corner" bugs.
        //
        //  ComputeSnap() is pure (no side-effects) — it returns a SnapResult.
        //  Callers can use it for live preview (WM_MOVING) or final commit.
        //
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Pure snap computation — returns the best snap positions for Left and Top
        /// given the panel's current geometry. Does NOT modify the panel.
        /// </summary>
        public KUID.Views.SnapResult ComputeSnap(
            double mL, double mT, double mW, double mH,
            KUID.Views.FencePanel? exclude = null)
        {
            if (!_settings.EnableSnapping)
                return KUID.Views.SnapResult.Empty;

            double tol = _settings.SnapTolerance;
            double mR  = mL + mW;
            double mB  = mT + mH;

            // Bordes del monitor en el que está el panel (antes: siempre el principal).
            var wa = exclude != null
                ? PlacementService.Instance.GetWorkAreaDip(exclude)
                : System.Windows.SystemParameters.WorkArea;

            // Per-axis bests — track distance AND result type separately
            double bestX = double.MaxValue, bestY = double.MaxValue;
            double snapX = mL,              snapY = mT;
            KUID.Views.SnapType typeX = KUID.Views.SnapType.None;
            KUID.Views.SnapType typeY = KUID.Views.SnapType.None;

            // ── 1. Panel-to-panel ─────────────────────────────────────────────
            foreach (var other in Fences)
            {
                if (exclude != null && ReferenceEquals(other, exclude)) continue;

                // Read physical pixel rect of the stationary panel, then convert to logical.
                // This is the ground truth — avoids accumulated WPF rounding drift in .Left/.Top.
                double oL, oT, oR, oB;
                var otherHwnd = new System.Windows.Interop.WindowInteropHelper(other).Handle;
                if (otherHwnd != IntPtr.Zero && GetWindowRect(otherHwnd, out RECT orc))
                {
                    var ops = System.Windows.PresentationSource.FromVisual(other);
                    double osX = ops?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
                    double osY = ops?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
                    oL = orc.Left   * osX;
                    oT = orc.Top    * osY;
                    oR = orc.Right  * osX;
                    oB = orc.Bottom * osY;
                }
                else
                {
                    oL = other.Left;
                    oR = other.Left  + other.Width;
                    oT = other.Top;
                    oB = other.Top   + other.Height;
                }

                // Proximity gates — panels must share range ± tol on the perpendicular axis
                bool overlapY = mB + tol > oT && mT - tol < oB;
                bool overlapX = mR + tol > oL && mL - tol < oR;

                // X axis (requires vertical overlap)
                if (overlapY)
                {
                    TrySnap(Math.Abs(mL - oL), oL,      ref bestX, ref snapX, ref typeX, KUID.Views.SnapType.Align,  tol);
                    TrySnap(Math.Abs(mR - oR), oR - mW, ref bestX, ref snapX, ref typeX, KUID.Views.SnapType.Align,  tol);
                    TrySnap(Math.Abs(mL - oR), oR,      ref bestX, ref snapX, ref typeX, KUID.Views.SnapType.Couple, tol);
                    TrySnap(Math.Abs(mR - oL), oL - mW, ref bestX, ref snapX, ref typeX, KUID.Views.SnapType.Couple, tol);
                }

                // Y axis (requires horizontal overlap)
                if (overlapX)
                {
                    TrySnap(Math.Abs(mT - oT), oT,      ref bestY, ref snapY, ref typeY, KUID.Views.SnapType.Align,  tol);
                    TrySnap(Math.Abs(mB - oB), oB - mH, ref bestY, ref snapY, ref typeY, KUID.Views.SnapType.Align,  tol);
                    TrySnap(Math.Abs(mT - oB), oB,      ref bestY, ref snapY, ref typeY, KUID.Views.SnapType.Couple, tol);
                    TrySnap(Math.Abs(mB - oT), oT - mH, ref bestY, ref snapY, ref typeY, KUID.Views.SnapType.Couple, tol);
                }
            }

            // ── 2. Screen-edge snapping ───────────────────────────────────────
            // Left/Right screen edges → X snap
            if (_settings.SnapToScreenEdges)
            {
                TrySnap(Math.Abs(mL - wa.Left),  wa.Left,       ref bestX, ref snapX, ref typeX, KUID.Views.SnapType.Screen, tol);
                TrySnap(Math.Abs(mR - wa.Right), wa.Right - mW, ref bestX, ref snapX, ref typeX, KUID.Views.SnapType.Screen, tol);

                // Top/Bottom screen edges → Y snap
                TrySnap(Math.Abs(mT - wa.Top),    wa.Top,        ref bestY, ref snapY, ref typeY, KUID.Views.SnapType.Screen, tol);
                TrySnap(Math.Abs(mB - wa.Bottom), wa.Bottom - mH,ref bestY, ref snapY, ref typeY, KUID.Views.SnapType.Screen, tol);
            }

            // ── 3. Centro de pantalla (opcional) ──────────────────────────────
            // Líneas de centro del área de trabajo del monitor del panel. Se imantan el borde izquierdo/superior,
            // el borde derecho/inferior y el centro del panel: así dos paneles pueden repartirse a ambos lados
            // de la línea central, o un panel quedar centrado, sin hacerlo a ojo.
            double? guideX = null, guideY = null;
            if (_settings.SnapToScreenCenter)
            {
                double cx = wa.Left + wa.Width  / 2.0;
                double cy = wa.Top  + wa.Height / 2.0;

                TrySnap(Math.Abs(mL - cx),             cx,           ref bestX, ref snapX, ref typeX, KUID.Views.SnapType.Center, tol);
                TrySnap(Math.Abs(mR - cx),             cx - mW,      ref bestX, ref snapX, ref typeX, KUID.Views.SnapType.Center, tol);
                TrySnap(Math.Abs(mL + mW / 2.0 - cx),  cx - mW / 2,  ref bestX, ref snapX, ref typeX, KUID.Views.SnapType.Center, tol);
                if (typeX == KUID.Views.SnapType.Center) guideX = cx;

                TrySnap(Math.Abs(mT - cy),             cy,           ref bestY, ref snapY, ref typeY, KUID.Views.SnapType.Center, tol);
                TrySnap(Math.Abs(mB - cy),             cy - mH,      ref bestY, ref snapY, ref typeY, KUID.Views.SnapType.Center, tol);
                TrySnap(Math.Abs(mT + mH / 2.0 - cy),  cy - mH / 2,  ref bestY, ref snapY, ref typeY, KUID.Views.SnapType.Center, tol);
                if (typeY == KUID.Views.SnapType.Center) guideY = cy;
            }

            // ── Build result ──────────────────────────────────────────────────
            double clampedX = Math.Max(wa.Left, Math.Min(wa.Right  - mW, snapX));
            double clampedY = Math.Max(wa.Top,  Math.Min(wa.Bottom - mH, snapY));

            return new KUID.Views.SnapResult
            {
                SnapX     = typeX != KUID.Views.SnapType.None ? clampedX : null,
                SnapY     = typeY != KUID.Views.SnapType.None ? clampedY : null,
                SnapXType = typeX,
                SnapYType = typeY,
                GuideX    = guideX,
                GuideY    = guideY,
            };
        }

        /// <summary>
        /// Apply the snap result to a FencePanel (Left / Top).
        /// Called on WM_EXITSIZEMOVE for final commit.
        /// </summary>
        public void ApplySnap(KUID.Views.FencePanel moving, KUID.Views.SnapResult snap)
        {
            if (!snap.HasAny) return;

            // Use SetWindowPos in physical pixels to avoid WPF's internal rounding.
            // Window.Left/Top are logical units; when written back they round to the nearest
            // physical pixel which can be 1-2 logical px off at non-100% DPI scales.
            // By working in physical px directly we guarantee pixel-perfect alignment.

            var hwnd = new System.Windows.Interop.WindowInteropHelper(moving).Handle;
            if (hwnd == IntPtr.Zero)
            {
                // Fallback if HWND not available yet
                if (snap.SnapX.HasValue) moving.Left = snap.SnapX.Value;
                if (snap.SnapY.HasValue) moving.Top  = snap.SnapY.Value;
                return;
            }

            // Get current physical rect
            GetWindowRect(hwnd, out RECT cur);

            // Get DPI scale from the window's PresentationSource
            var ps = System.Windows.PresentationSource.FromVisual(moving);
            double scaleX = ps?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double scaleY = ps?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

            int physW = cur.Right  - cur.Left;
            int physH = cur.Bottom - cur.Top;

            // Convert target logical snap coords → physical pixels
            int newPhysL = snap.SnapX.HasValue
                ? (int)Math.Round(snap.SnapX.Value * scaleX)
                : cur.Left;
            int newPhysT = snap.SnapY.HasValue
                ? (int)Math.Round(snap.SnapY.Value * scaleY)
                : cur.Top;

            const uint SWP_NOSIZE     = 0x0001;
            const uint SWP_NOACTIVATE = 0x0010;
            const uint SWP_NOZORDER   = 0x0004;

            SetWindowPos(hwnd, IntPtr.Zero,
                newPhysL, newPhysT, physW, physH,
                SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOZORDER);

            // Sync WPF logical properties so SaveLayout reads the correct position
            moving.Left = newPhysL / scaleX;
            moving.Top  = newPhysT / scaleY;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndAfter,
            int x, int y, int cx, int cy, uint uFlags);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        /// <summary>
        /// Convenience: compute + apply in one call (used for resize commit).
        /// </summary>
        public KUID.Views.SnapResult SnapToOtherPanels(KUID.Views.FencePanel moving)
        {
            // Read physical position of moving panel for pixel-accurate snap computation
            double mL = moving.Left, mT = moving.Top, mW = moving.Width, mH = moving.Height;
            var movingHwnd = new System.Windows.Interop.WindowInteropHelper(moving).Handle;
            if (movingHwnd != IntPtr.Zero && GetWindowRect(movingHwnd, out RECT mrc))
            {
                var mps = System.Windows.PresentationSource.FromVisual(moving);
                double msX = mps?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
                double msY = mps?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
                mL = mrc.Left   * msX;
                mT = mrc.Top    * msY;
                mW = (mrc.Right  - mrc.Left) * msX;
                mH = (mrc.Bottom - mrc.Top)  * msY;
            }

            var snap = ComputeSnap(mL, mT, mW, mH, moving);
            ApplySnap(moving, snap);
            return snap;
        }

        /// <summary>
        /// Conditional TrySnap — only updates the best if distance is within tolerance
        /// AND strictly closer than the current best.
        /// Alignment beats coupling at the same distance (caller orders them first).
        /// </summary>
        private static void TrySnap(double dist, double candidate,
                                    ref double bestDist, ref double bestSnap,
                                    ref KUID.Views.SnapType bestType,
                                    KUID.Views.SnapType type, double tol)
        {
            if (dist < tol && dist < bestDist)
            {
                bestDist = dist;
                bestSnap = candidate;
                bestType = type;
            }
        }

        // ── Grid layout ────────────────────────────────────────────────────────
        /// <summary>
        /// Snaps a fence to a virtual grid dividing the screen into NxM cells.
        /// Called during resize to give Fences-6-style grid-aligned sizing.
        /// gridCols and gridRows come from AppSettings.
        /// </summary>
        public void SnapToGrid(FencePanel moving)
        {
            // Grid snap — solo para REDIMENSIONAR, nunca para mover.
            // Ajusta el ancho y alto del panel a múltiplos de la celda de cuadrícula.
            // NO modifica Left ni Top: la posición la controla el usuario, no la cuadrícula.
            if (!_settings.EnableGrid) return;

            var wa = PlacementService.Instance.GetWorkAreaDip(moving);
            int cols = Math.Max(1, _settings.GridColumns);
            int rows = Math.Max(1, _settings.GridRows);
            double cellW = wa.Width  / cols;
            double cellH = wa.Height / rows;
            const double tol = 20.0; // tolerancia fija de 20 px — más generosa que SnapTolerance

            // Snap Ancho: redondea Width al múltiplo de celda más cercano
            double snapW = Math.Round(moving.Width  / cellW) * cellW;
            if (Math.Abs(moving.Width  - snapW) < tol)
                moving.Width  = Math.Max(moving.MinWidth,  snapW);

            // Snap Alto: redondea Height al múltiplo de celda más cercano
            double snapH = Math.Round(moving.Height / cellH) * cellH;
            if (Math.Abs(moving.Height - snapH) < tol)
                moving.Height = Math.Max(moving.MinHeight, snapH);

            // Left y Top nunca se tocan aquí — posición libre, tamaño ajustado a cuadrícula.
        }

        // ── Exit ───────────────────────────────────────────────────────────────
        private bool _exitStarted;

        /// <summary>
        /// Cierra KUID. Protegido contra reentrada (dos salidas a la vez harían doble guardado y doble
        /// liberación) y, si algo falla al cerrar, se fuerza el cierre: el usuario nunca se queda sin poder salir.
        /// </summary>
        public void ExitApplication()
        {
            if (_exitStarted) return;
            _exitStarted = true;

            try
            {
                ExitCore();
            }
            catch (System.Exception err)
            {
                Logger.Error("Error al cerrar KUID; se fuerza el cierre.", err);
                System.Windows.Application.Current?.Shutdown();
            }
        }

        private void ExitCore()
        {
            _autoSaveTimer?.Dispose();
            PerformanceCoordinator.Instance.Stop();
            PerformanceState.Changed -= OnPerformanceChanged;
            PeekService.Instance.Stop();
            DesktopWatcherService.Instance.Stop();
            WindowsIntegrationService.Instance.Stop();
            DesktopEnvironmentWatcher.Instance.EnvironmentChanged -= OnDesktopEnvironmentChanged;
            DesktopEnvironmentWatcher.Instance.Stop();
            // Save FIRST with full Fences list intact, then set _isExiting
            // so Closed handlers don't overwrite the clean snapshot.
            SaveLayoutNow();
            SaveSettingsNow();
            // SaveLayoutNow needs the debounce timer alive so it can cancel the pending save
            // before forcing the final snapshot. Dispose it only after both final saves.
            _saveDebounceTimer?.Dispose();
            _isExiting = true;

            // Liberar lo que sigue vivo: suscripción estática y hilos de escritura (ya vaciados arriba).
            WindowsIntegrationService.Instance.ThemeChanged -= OnSystemThemeChanged;
            _settingsDebounce?.Stop();
            _layoutWriter?.Dispose();
            _settingsWriter?.Dispose();

            _trayIcon?.Dispose();
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
                System.Windows.Application.Current.Shutdown());
        }
    }
}
