using KUID.Models;
using KUID.Services;
using FontAwesome.Sharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace KUID.Views
{
    public partial class FencePanel
    {
        // ── Folder Portal Logic (Fences 6) ─────────────────────────────────────
        public void SetupFolderPortal(string path)
        {
            if (!System.IO.Directory.Exists(path)) return;

            IsFolderPortal = true;
            FolderPortalPath = path;

            if (BtnFolderPortal != null) BtnFolderPortal.Visibility = Visibility.Visible;
            if (MenuPortalOpen != null) MenuPortalOpen.Visibility = Visibility.Visible;
            if (MenuPortalDetach != null) MenuPortalDetach.Visibility = Visibility.Visible;
            if (MenuPortalChange != null) MenuPortalChange.Header = "📁  Cambiar carpeta vinculada...";

            TitleText.ToolTip = $"Portal de carpeta: {path}\nDoble clic para renombrar";

            StopFolderPortalWatcher();
            LoadFolderPortalContents();

            if (PerformanceState.Current.LivePortalRefresh)
            {
                _portalPausedByPlan = false;
                StartFolderPortalWatcher(path);
            }
            else
            {
                _portalPausedByPlan = true;   // en modo Gaming no se vigila; al salir se recarga y se vuelve a vigilar
            }
        }

        private void StartFolderPortalWatcher(string path)
        {
            try
            {
                _portalWatcher = new System.IO.FileSystemWatcher(path)
                {
                    NotifyFilter = System.IO.NotifyFilters.FileName | System.IO.NotifyFilters.LastWrite | System.IO.NotifyFilters.DirectoryName,
                    EnableRaisingEvents = true
                };
                _portalWatcher.Created += OnPortalDirectoryChanged;
                _portalWatcher.Deleted += OnPortalDirectoryChanged;
                _portalWatcher.Renamed += OnPortalDirectoryChanged;
                _portalWatcher.Changed += OnPortalDirectoryChanged;
            }
            catch (Exception ex)
            {
                Logger.Warn($"No se pudo iniciar FileSystemWatcher para el portal {path}: {ex.Message}");
            }
        }

        /// <summary>Pausa (live=false) o reanuda (live=true) la vigilancia en vivo de la carpeta del portal.</summary>
        private void SetLivePortalRefresh(bool live)
        {
            if (!IsFolderPortal || string.IsNullOrWhiteSpace(FolderPortalPath)) return;

            if (!live)
            {
                if (_portalWatcher != null)
                {
                    StopFolderPortalWatcher();
                    _portalPausedByPlan = true;
                }
                return;
            }

            if (!_portalPausedByPlan) return;
            _portalPausedByPlan = false;
            if (!System.IO.Directory.Exists(FolderPortalPath)) return;

            LoadFolderPortalContents();                 // lo que cambió mientras estaba en pausa
            StartFolderPortalWatcher(FolderPortalPath);
        }

        public void StopFolderPortalWatcher()
        {
            if (_portalWatcher != null)
            {
                _portalWatcher.EnableRaisingEvents = false;
                _portalWatcher.Created -= OnPortalDirectoryChanged;
                _portalWatcher.Deleted -= OnPortalDirectoryChanged;
                _portalWatcher.Renamed -= OnPortalDirectoryChanged;
                _portalWatcher.Changed -= OnPortalDirectoryChanged;
                _portalWatcher.Dispose();
                _portalWatcher = null;
            }
            _portalDebounce?.Dispose();
            _portalDebounce = null;
        }

        public void LoadFolderPortalContents()
        {
            if (!IsFolderPortal || string.IsNullOrWhiteSpace(FolderPortalPath) || !System.IO.Directory.Exists(FolderPortalPath))
                return;

            try
            {
                var dir = new System.IO.DirectoryInfo(FolderPortalPath);
                var items = new List<FenceShortcut>();

                foreach (var subDir in dir.GetDirectories())
                {
                    if ((subDir.Attributes & System.IO.FileAttributes.Hidden) != 0) continue;
                    items.Add(new FenceShortcut
                    {
                        Name = subDir.Name,
                        Path = subDir.FullName,
                        Icon = IconLoader.LoadIcon(subDir.FullName)
                    });
                }

                foreach (var file in dir.GetFiles())
                {
                    if ((file.Attributes & System.IO.FileAttributes.Hidden) != 0) continue;
                    if (file.Extension.Equals(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                    items.Add(new FenceShortcut
                    {
                        Name = System.IO.Path.GetFileNameWithoutExtension(file.Name),
                        Path = file.FullName,
                        Icon = IconLoader.LoadIcon(file.FullName)
                    });
                }

                Shortcuts.Clear();
                foreach (var it in items)
                    Shortcuts.Add(it);

                RefreshUI();
            }
            catch (Exception ex)
            {
                Logger.Warn($"Error leyendo directorio del portal {FolderPortalPath}: {ex.Message}");
            }
        }

        private void OnPortalDirectoryChanged(object sender, System.IO.FileSystemEventArgs e)
        {
            _portalDebounce ??= new System.Threading.Timer(_ =>
            {
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => LoadFolderPortalContents()));
            }, null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);

            _portalDebounce.Change(400, System.Threading.Timeout.Infinite);
        }

        private void BtnFolderPortal_Click(object sender, RoutedEventArgs e)
        {
            if (IsFolderPortal && !string.IsNullOrWhiteSpace(FolderPortalPath) && System.IO.Directory.Exists(FolderPortalPath))
            {
                try { System.Diagnostics.Process.Start("explorer.exe", FolderPortalPath); }
                catch (System.Exception err) { Logger.Warn("No se pudo abrir la carpeta del portal en el Explorador", err); }
            }
        }

        private void MenuPortalChange_Click(object sender, RoutedEventArgs e)
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Selecciona una carpeta para vincularla a este Fence como Portal (Fences 6)",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true
            };
            if (!string.IsNullOrWhiteSpace(FolderPortalPath) && System.IO.Directory.Exists(FolderPortalPath))
                dlg.SelectedPath = FolderPortalPath;

            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && System.IO.Directory.Exists(dlg.SelectedPath))
            {
                SetupFolderPortal(dlg.SelectedPath);
                if (FenceTitle == "Nuevo Fence" || string.IsNullOrWhiteSpace(FenceTitle))
                {
                    FenceTitle = System.IO.Path.GetFileName(dlg.SelectedPath);
                    TitleText.Text = FenceTitle;
                }
                FenceManager.Instance.SaveLayout();
            }
        }

        private void MenuPortalDetach_Click(object sender, RoutedEventArgs e)
        {
            IsFolderPortal = false;
            StopFolderPortalWatcher();
            if (BtnFolderPortal != null) BtnFolderPortal.Visibility = Visibility.Collapsed;
            if (MenuPortalOpen != null) MenuPortalOpen.Visibility = Visibility.Collapsed;
            if (MenuPortalDetach != null) MenuPortalDetach.Visibility = Visibility.Collapsed;
            if (MenuPortalChange != null) MenuPortalChange.Header = "📁  Vincular a carpeta (Portal)...";
            TitleText.ToolTip = "Doble clic para renombrar";
            FenceManager.Instance.SaveLayout();
        }

        private void MenuReload_Click(object sender, RoutedEventArgs e)
        {
            if (IsFolderPortal) LoadFolderPortalContents();
            else ReloadAllIcons();
        }

        private void MenuRename_Click(object sender, RoutedEventArgs e)
        {
            BeginRename();
        }
    }
}
