using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace KUID.Services
{
    /// <summary>
    /// Watches the Windows Desktop folder(s) for shortcut changes.
    /// When a .lnk is renamed, deleted, or added, notifies FenceManager
    /// so affected panels can refresh their icon/name.
    /// </summary>
    public sealed class DesktopWatcherService : IDisposable
    {
        // ── Singleton ──────────────────────────────────────────────────────────
        private static DesktopWatcherService? _instance;
        public static DesktopWatcherService Instance =>
            _instance ??= new DesktopWatcherService();
        private DesktopWatcherService() { }

        // ── State ──────────────────────────────────────────────────────────────
        private FileSystemWatcher? _userWatcher;
        private FileSystemWatcher? _publicWatcher;
        private bool _disposed;
        private bool _started;
        private readonly object _gate = new object();

        // Debounce — desktop events fire in bursts. Los eventos se ACUMULAN en el lote y el
        // temporizador procesa todos (antes solo se procesaba el primero).
        private readonly DesktopChangeBatch _batch = new DesktopChangeBatch();
        private System.Threading.Timer? _debounce;
        private System.Threading.Timer? _restartTimer;
        private System.Threading.Timer? _moveCheckTimer;   // detecta que el usuario cambió la ubicación de la carpeta Escritorio
        private string _watchedDesktop = string.Empty;
        private int _moveTicks;
        private const int DebounceMs = 1500;
        private const int RestartDelayMs = 2000;
        private const int MoveCheckMs = 15000;

        // ── Public API ─────────────────────────────────────────────────────────
        public void Start()
        {
            lock (_gate)
            {
                if (_started) return;   // idempotente: nunca vigilantes duplicados
                _started = true;
                CreateWatchers();

                // La carpeta Escritorio puede moverse mientras KUID está abierto (Propiedades → Ubicación,
                // OneDrive…): cada pocos segundos se compara con la que se está vigilando.
                _moveCheckTimer ??= new System.Threading.Timer(
                    _ => CheckDesktopMoved(), null, MoveCheckMs, MoveCheckMs);
            }
        }

        public void Stop()
        {
            lock (_gate)
            {
                _started = false;
                DisposeWatchers();

                _debounce?.Dispose();
                _debounce = null;
                _restartTimer?.Dispose();
                _restartTimer = null;
                _moveCheckTimer?.Dispose();
                _moveCheckTimer = null;

                _batch.Drain();   // descarta lo pendiente
            }
        }

        // ── Internal ──────────────────────────────────────────────────────────
        private void CreateWatchers()
        {
            _watchedDesktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            WatchFolder(_watchedDesktop, ref _userWatcher);

            // Also watch the public desktop (shared shortcuts)
            string publicDesktop = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
            if (Directory.Exists(publicDesktop))
                WatchFolder(publicDesktop, ref _publicWatcher);
        }

        /// <summary>Si la carpeta Escritorio cambió de sitio: se vuelve a vigilar la nueva y se reubican los accesos.</summary>
        private void CheckDesktopMoved()
        {
            try
            {
                string current = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                lock (_gate)
                {
                    if (!_started) return;
                    if (string.Equals(current, _watchedDesktop, StringComparison.OrdinalIgnoreCase))
                    {
                        // Cada ~minuto se revalidan los accesos: así una carpeta movida fuera del escritorio se corrige sola.
                        if (++_moveTicks % 4 == 0)
                            Application.Current?.Dispatcher.BeginInvoke(
                                System.Windows.Threading.DispatcherPriority.Background,
                                new Action(RevalidateAllShortcuts));
                        return;
                    }

                    Logger.Info($"La carpeta Escritorio cambió de «{_watchedDesktop}» a «{current}»; se reubican los accesos.");
                    DisposeWatchers();
                    CreateWatchers();
                }

                Application.Current?.Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(RevalidateAllShortcuts));
            }
            catch (Exception ex) { Logger.Warn("Error al comprobar la ubicación del Escritorio", ex); }
        }

        /// <summary>Revalida los accesos de todos los paneles (hilo de interfaz).</summary>
        public static void RevalidateAllShortcuts()
        {
            foreach (var fence in FenceManager.Instance.Fences.ToList())
            {
                try { fence.RevalidateShortcuts(); }
                catch (Exception ex) { Logger.Warn("Error al revalidar los accesos de un panel", ex); }
            }
        }

        private void DisposeWatchers()
        {
            DisposeWatcher(ref _userWatcher);
            DisposeWatcher(ref _publicWatcher);
        }

        private void DisposeWatcher(ref FileSystemWatcher? watcher)
        {
            if (watcher == null) return;

            watcher.EnableRaisingEvents = false;
            watcher.Created -= OnChanged;
            watcher.Deleted -= OnChanged;
            watcher.Renamed -= OnRenamed;
            watcher.Error   -= OnError;
            watcher.Dispose();
            watcher = null;
        }

        private void WatchFolder(string path, ref FileSystemWatcher? watcher)
        {
            try
            {
                watcher = new FileSystemWatcher(path)
                {
                    NotifyFilter          = NotifyFilters.FileName | NotifyFilters.LastWrite,
                    IncludeSubdirectories = false,
                    InternalBufferSize    = 64 * 1024,   // 8 KB por defecto se desborda con ráfagas
                    EnableRaisingEvents   = true
                };

                watcher.Created += OnChanged;
                watcher.Deleted += OnChanged;
                watcher.Renamed += OnRenamed;
                watcher.Error   += OnError;
            }
            catch (Exception ex)
            {
                Logger.Warn($"No se pudo vigilar la carpeta {path}.", ex);
            }
        }

        private void OnChanged(object sender, FileSystemEventArgs e) =>
            ScheduleRefresh(e.FullPath, e.ChangeType);

        private void OnRenamed(object sender, RenamedEventArgs e) =>
            ScheduleRefresh(e.FullPath, WatcherChangeTypes.Renamed, e.OldFullPath);

        private void ScheduleRefresh(string path, WatcherChangeTypes type,
                                     string? oldPath = null)
        {
            _batch.Add(path, type, oldPath);

            lock (_gate)
            {
                if (!_started) return;

                _debounce ??= new System.Threading.Timer(
                    _ => FlushBatch(), null,
                    System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);

                _debounce.Change(DebounceMs, System.Threading.Timeout.Infinite);
            }
        }

        /// <summary>Hilo del pool: reduce el lote y procesa TODOS sus cambios en el hilo de interfaz.</summary>
        private void FlushBatch()
        {
            var changes = _batch.Drain();
            if (changes.Count == 0) return;

            Application.Current?.Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() =>
                {
                    foreach (var change in changes)
                    {
                        try { ProcessChange(change.Path, change.Type, change.OldPath); }
                        catch (Exception ex)
                        {
                            Logger.Warn($"Error al procesar un cambio del escritorio ({change.Type}).", ex);
                        }
                    }
                }));
        }

        private static void ProcessChange(string path, WatcherChangeTypes type,
                                          string? oldPath)
        {
            foreach (var fence in FenceManager.Instance.Fences)
            {
                foreach (var sc in fence.Shortcuts.ToList())
                {
                    bool affected =
                        sc.Path.Equals(path,    StringComparison.OrdinalIgnoreCase) ||
                        sc.Path.Equals(oldPath, StringComparison.OrdinalIgnoreCase);

                    if (!affected) continue;

                    switch (type)
                    {
                        case WatcherChangeTypes.Deleted:
                            // Antes se le escribía «⚠ » al nombre y se guardaba para siempre. Ahora el nombre queda
                            // limpio: si hay copia privada el acceso sigue funcionando; si no, se marca como no disponible.
                            ShortcutVault.Resolve(sc);
                            fence.RefreshUI();
                            break;

                        case WatcherChangeTypes.Renamed when oldPath != null:
                            sc.Path = path;
                            sc.Name = Path.GetFileNameWithoutExtension(path);
                            sc.BackupPath = ShortcutVault.TryBackup(path);
                            ShortcutVault.Resolve(sc);
                            fence.RefreshUI();
                            break;

                        case WatcherChangeTypes.Created:
                        case WatcherChangeTypes.Changed:
                            ShortcutVault.Resolve(sc);
                            fence.ReloadShortcutIcon(sc);
                            break;
                    }
                }
            }

            // Auto-organize newly created files on desktop (Fences 6 Rules Engine)
            if (type == WatcherChangeTypes.Created && FenceManager.Instance.Settings.EnableAutoOrganize)
            {
                AutoOrganizeFile(path);
            }
        }

        public static bool AutoOrganizeFile(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".ini" || ext == ".tmp") return false;

            // Don't re-add if already inside any fence
            foreach (var f in FenceManager.Instance.Fences)
            {
                if (f.Shortcuts.Any(s => s.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
                    return false;
            }

            var rules = FenceManager.Instance.Settings.OrganizingRules;
            if (rules == null) return false;

            foreach (var rule in rules.Where(r => r.Enabled))
            {
                var extensions = rule.Extensions.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                                .Select(e => e.StartsWith(".") ? e.ToLowerInvariant() : "." + e.ToLowerInvariant())
                                                .ToList();
                if (extensions.Contains(ext))
                {
                    var targetFence = FenceManager.Instance.Fences.FirstOrDefault(f => f.FenceTitle.Equals(rule.TargetFenceTitle, StringComparison.OrdinalIgnoreCase));
                    if (targetFence == null)
                    {
                        targetFence = FenceManager.Instance.CreateFence(rule.TargetFenceTitle);
                    }
                    targetFence.AddShortcut(path);
                    FenceManager.Instance.SaveLayout();
                    return true;
                }
            }
            return false;
        }

        public int OrganizeCurrentDesktop()
        {
            int count = 0;
            string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (!Directory.Exists(userDesktop)) return 0;

            var files = Directory.GetFiles(userDesktop);
            foreach (var file in files)
            {
                try
                {
                    var attr = File.GetAttributes(file);
                    if ((attr & FileAttributes.Hidden) != 0) continue;
                    if (AutoOrganizeFile(file))
                        count++;
                }
                catch (System.Exception err) { Logger.Warn("Error al organizar un archivo del escritorio", err); }
            }
            return count;
        }

        /// <summary>
        /// Un FileSystemWatcher que da error (p. ej. desbordamiento del búfer) puede quedar sordo:
        /// se recrea pasados unos segundos.
        /// </summary>
        private void OnError(object sender, ErrorEventArgs e)
        {
            Logger.Warn("Error del vigilante del escritorio; se reiniciará.", e.GetException());

            lock (_gate)
            {
                if (!_started) return;

                _restartTimer ??= new System.Threading.Timer(
                    _ => RestartWatchers(), null,
                    System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);

                _restartTimer.Change(RestartDelayMs, System.Threading.Timeout.Infinite);
            }
        }

        private void RestartWatchers()
        {
            lock (_gate)
            {
                if (!_started) return;

                DisposeWatchers();
                CreateWatchers();
            }

            Logger.Info("Vigilante del escritorio reiniciado tras un error.");
        }

        // ── Dispose ───────────────────────────────────────────────────────────
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
    }
}
