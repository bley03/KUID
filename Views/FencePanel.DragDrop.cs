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
        // ── Drag & Drop ────────────────────────────────────────────────────────
        // Un panel enrollado (Auto-Roll) solo mide lo que su barra de título: el área de contenido, que es la que
        // acepta soltar, está oculta. Durante un arrastre WPF no emite MouseEnter, así que el panel nunca se abría
        // y no había dónde soltar la app. Aquí, sobre cualquier parte del panel (barra incluida), se expande.
        private void MainBorder_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (!ShellVirtualItems.HasDroppable(e.Data)) return;

            _isDragging = true;                      // mientras dure el arrastre el auto-colapso espera
            _autoRollCollapseTimer?.Stop();
            if (_isCollapsed) ExpandContent(animate: true);
            if (CurrentRestMode != RestModes.Normal && !_restRevealed) RestReveal();   // modo Fantasma / barra limpia

            // Sobre la barra de título no se puede soltar: que el cursor lo indique. Sobre el contenido,
            // ContentBorder_PreviewDragOver (que se ejecuta después, sin que esto marque el evento como manejado) fija el efecto.
            bool overContent = ContentBorder.IsVisible && ContentBorder.ActualHeight > 0 &&
                               new Rect(0, 0, ContentBorder.ActualWidth, ContentBorder.ActualHeight)
                                   .Contains(e.GetPosition(ContentBorder));
            if (!overContent) e.Effects = DragDropEffects.None;
        }

        private void MainBorder_DragLeave(object sender, DragEventArgs e)
        {
            // DragLeave también salta al pasar entre elementos internos: solo cuenta si el cursor salió del panel.
            if (IsCursorPhysicallyOverWindow()) return;

            _isDragging = false;
            HideInsertionLine();
            if (Mode == FenceMode.AutoRoll && !_isPinned) ScheduleAutoRollCollapse();
        }

        private void ContentBorder_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (!ShellVirtualItems.HasDroppable(e.Data)) return;
            _isDragging = true;
            if (_isCollapsed) ExpandContent(animate: true);
            DropHint.Visibility = Visibility.Visible;
            e.Effects = DragDropEffects.Link;
            e.Handled = true;

            // Arrastrar un icono sobre su propio panel = reordenar: se muestra dónde caerá.
            if (IsOwnItemDrag(e))
            {
                var spot = LocateInsertion(e);
                if (spot.HasValue) ShowInsertionLine(spot.Value);
                else HideInsertionLine();
            }
            else
            {
                HideInsertionLine();
            }
        }

        private void ContentBorder_DragLeave(object sender, DragEventArgs e)
        {
            _isDragging = false;
            HideInsertionLine();
            DropHint.Visibility = Shortcuts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ── Reordenar iconos dentro del panel ──────────────────────────────────
        private System.Windows.Documents.AdornerLayer? _insertionLayer;
        private InsertionLineAdorner? _insertionLine;

        /// <summary>true si lo que se arrastra es un icono de ESTE mismo panel (y no es un portal).</summary>
        private bool IsOwnItemDrag(DragEventArgs e)
            => !IsFolderPortal
               && e.Data.GetDataPresent(SourceFenceFormat)
               && ReferenceEquals(e.Data.GetData(SourceFenceFormat), this);

        /// <summary>Rectángulos reales de los iconos, en coordenadas de la lista. null si aún no están todos generados.</summary>
        private List<RectD>? GetItemBounds()
        {
            var bounds = new List<RectD>(Shortcuts.Count);
            for (int i = 0; i < Shortcuts.Count; i++)
            {
                if (ContentItems.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement fe || fe.ActualWidth <= 0)
                    return null;

                var r = fe.TransformToAncestor(ContentItems)
                          .TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
                bounds.Add(new RectD(r.Left, r.Top, r.Width, r.Height));
            }
            return bounds;
        }

        private InsertionPoint? LocateInsertion(DragEventArgs e)
        {
            var bounds = GetItemBounds();
            if (bounds == null) return null;

            var p = e.GetPosition(ContentItems);
            return ReorderMath.FindInsertion(bounds, p.X, p.Y);
        }

        private void ShowInsertionLine(InsertionPoint point)
        {
            _insertionLayer ??= System.Windows.Documents.AdornerLayer.GetAdornerLayer(ContentItems);
            if (_insertionLayer == null) return;   // sin capa de adornos no hay indicador (el reordenado funciona igual)

            if (_insertionLine == null)
            {
                _insertionLine = new InsertionLineAdorner(ContentItems, _accentColor);
                _insertionLayer.Add(_insertionLine);
            }

            _insertionLine.SetLine(point.LineX, point.LineTop, point.LineBottom);
        }

        private void HideInsertionLine()
        {
            if (_insertionLine == null) return;

            _insertionLayer?.Remove(_insertionLine);
            _insertionLine = null;
        }

        private void ReorderDrop(string path, DragEventArgs e)
        {
            var shortcut = Shortcuts.FirstOrDefault(s => s.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (shortcut == null) return;

            var spot = LocateInsertion(e);
            if (!spot.HasValue) return;

            int from = Shortcuts.IndexOf(shortcut);
            int to = ReorderMath.FinalIndex(from, spot.Value.Index, Shortcuts.Count);
            if (to < 0 || to == from) return;   // lo soltó donde ya estaba

            Shortcuts.Move(from, to);
            FenceManager.Instance.SaveLayout();
        }

        private void ContentBorder_Drop(object sender, DragEventArgs e)
        {
            _isDragging = false;
            HideInsertionLine();
            DropHint.Visibility = Shortcuts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            try
            {
                HandleDrop(e);
            }
            catch (Exception err)
            {
                // Un fallo al soltar nunca debe pasar en silencio ni dejar colgada la operación de arrastre.
                Logger.Error("Error al soltar elementos en un panel.", err);
                MessageBox.Show(
                    "No se pudieron añadir los elementos al panel.\n\nDetalles en: " + Logger.LogFolderPath,
                    "KUID", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                // El cursor sigue encima del panel tras soltar: colapsar aquí lo dejaba cerrado/en blanco
                // (MouseEnter no se repite). Se programa el colapso y el temporizador comprueba el cursor.
                if (Mode == FenceMode.AutoRoll && !_isPinned) ScheduleAutoRollCollapse();
            }
        }

        private void HandleDrop(DragEventArgs e)
        {
            if (!ShellVirtualItems.HasDroppable(e.Data)) return;
            string[] files = ShellVirtualItems.GetDroppedPaths(e.Data);   // FileDrop + elementos del shell (Papelera, Este equipo…)
            if (files.Length == 0) return;

            // Un icono soltado sobre su propio panel se REORDENA (no hay nada que añadir ni copiar).
            // En un portal el orden lo marca la carpeta, así que no se reordena.
            if (e.Data.GetDataPresent(SourceFenceFormat) && ReferenceEquals(e.Data.GetData(SourceFenceFormat), this))
            {
                if (!IsFolderPortal) ReorderDrop(files[0], e);
                return;
            }

            // Portal de carpeta: se COPIAN los archivos a la carpeta (sin sobrescribir, fuera del hilo de UI).
            if (IsFolderPortal && !string.IsNullOrWhiteSpace(FolderPortalPath) && System.IO.Directory.Exists(FolderPortalPath))
            {
                var real = files.Where(f => !ShellVirtualItems.IsVirtual(f)).ToArray();   // un portal solo copia archivos reales
                if (real.Length > 0) _ = DropIntoPortalAsync(real, FolderPortalPath);
                return;
            }

            // Arrastre desde otro panel: por defecto MUEVE el acceso (sin duplicarlo); con Ctrl lo copia.
            // Desde un portal siempre es una copia: su contenido es el reflejo de una carpeta real.
            IShortcutContainer? origin = e.Data.GetDataPresent(SourceFenceFormat)
                ? e.Data.GetData(SourceFenceFormat) as IShortcutContainer
                : null;
            bool copyRequested = (e.KeyStates & DragDropKeyStates.ControlKey) != 0;
            bool isMove = origin != null && !ReferenceEquals(origin, this) && !copyRequested && !origin.IsFolderPortal;

            _ = AddDroppedAsync(files, origin, isMove);
        }

        /// <summary>
        /// Añade (o mueve desde otro panel) los elementos soltados. La extracción de iconos es lo lento:
        /// se cede la CPU a la interfaz cada ~40 ms para que soltar muchos archivos no congele el panel.
        /// </summary>
        private async System.Threading.Tasks.Task AddDroppedAsync(string[] files, IShortcutContainer? origin, bool isMove)
        {
            try
            {
                int changes = 0;
                var slice = Stopwatch.StartNew();

                foreach (var path in files)
                {
                    if (!IsLoaded) break;   // el panel se cerró durante la operación

                    bool nowHere = AddShortcut(path, refresh: false);
                    if (nowHere) changes++;

                    // Solo se quita del origen si el acceso quedó (o ya estaba) en este panel:
                    // un movimiento fallido jamás hace desaparecer un acceso.
                    if (isMove && (nowHere || ContainsPath(path)) && origin!.RemoveShortcutByPath(path))
                        changes++;

                    if (slice.ElapsedMilliseconds > 40)
                    {
                        RefreshUI();   // se ven aparecer los iconos por tandas, sin recalcular todo por cada uno
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                        slice.Restart();
                    }
                }

                if (IsLoaded) RefreshUI();
                if (changes > 0) FenceManager.Instance.SaveLayout();
            }
            catch (Exception err)
            {
                Logger.Error("Error al añadir elementos soltados en un panel.", err);
                MessageBox.Show(
                    "No se pudieron añadir todos los elementos al panel.\n\nDetalles en: " + Logger.LogFolderPath,
                    "KUID", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async System.Threading.Tasks.Task DropIntoPortalAsync(string[] files, string folder)
        {
            try
            {
                var results = await System.Threading.Tasks.Task.Run(() => PortalFileOperations.CopyInto(files, folder));

                if (!IsLoaded) return;   // el panel se cerró mientras se copiaba

                LoadFolderPortalContents();
                ReportPortalDrop(results);
            }
            catch (Exception err)
            {
                Logger.Error("Error al copiar elementos al portal.", err);
            }
        }

        private static void ReportPortalDrop(IReadOnlyList<CopyItemResult> results)
        {
            foreach (var r in results.Where(r => r.WasRenamed))
                Logger.Info($"Portal: '{System.IO.Path.GetFileName(r.Source)}' ya existía; se copió como '{System.IO.Path.GetFileName(r.Destination!)}'.");

            var problems = results.Where(r => r.Outcome is CopyOutcome.Failed
                                                      or CopyOutcome.SkippedMissing
                                                      or CopyOutcome.SkippedIntoItself).ToList();
            if (problems.Count == 0) return;

            var sb = new System.Text.StringBuilder("Algunos elementos no se copiaron al portal:\n\n");
            foreach (var p in problems.Take(8))
                sb.AppendLine($"• {System.IO.Path.GetFileName(p.Source.TrimEnd('\\', '/'))}: {DescribeProblem(p)}");
            if (problems.Count > 8) sb.AppendLine($"… y {problems.Count - 8} más.");

            MessageBox.Show(sb.ToString(), "Portal de carpeta", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private static string DescribeProblem(CopyItemResult r) => r.Outcome switch
        {
            CopyOutcome.Failed            => r.Error ?? "error desconocido",
            CopyOutcome.SkippedMissing    => "ya no existe",
            CopyOutcome.SkippedIntoItself => "no se puede copiar una carpeta dentro de sí misma",
            _                             => "omitido"
        };

        // ── Shortcut Management ────────────────────────────────────────────────
        /// <summary>Añade un acceso. Devuelve true si se añadió; false si no existe o ya estaba en el panel.</summary>
        public bool AddShortcut(string path, bool refresh = true)
        {
            bool virt = ShellVirtualItems.IsVirtual(path);
            if (!virt && !File.Exists(path) && !Directory.Exists(path)) return false;
            if (ContainsPath(path)) return false;

            Shortcuts.Add(new FenceShortcut
            {
                Name = virt ? ShellVirtualItems.GetDisplayName(path) : Path.GetFileNameWithoutExtension(path).TrimEnd(),
                Path = path,
                BackupPath = ShortcutVault.TryBackup(path),   // copia privada: sigue funcionando si lo borran del escritorio
                FileId = FileIdentity.TryGetId(path),         // ID de Windows: permite seguirlo si lo mueven de carpeta
                Icon = IconLoader.LoadIcon(path)
            });

            if (refresh) RefreshUI();   // al soltar muchos, quien llama refresca una sola vez (antes era O(n²))
            return true;
        }

        public bool ContainsPath(string path)
            => Shortcuts.Any(s => s.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

        /// <summary>Quita un acceso por su ruta (no guarda el layout: lo hace quien orquesta la operación).</summary>
        public bool RemoveShortcutByPath(string path)
        {
            var sc = Shortcuts.FirstOrDefault(s => s.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (sc == null) return false;

            Shortcuts.Remove(sc);
            RefreshUI();
            return true;
        }

        /// <summary>Force-reload every icon — callable from settings or context menu.</summary>
        public void ReloadAllIcons()
        {
            foreach (var sc in Shortcuts)
            {
                ShortcutVault.Resolve(sc);
                sc.Icon = IconLoader.LoadIcon(ShortcutVault.EffectivePath(sc));
            }
            RefreshUI();
            FenceManager.Instance.SaveLayout();
        }

        /// <summary>Revalida todos los accesos del panel (escritorio movido, archivos borrados…). Lo llama el vigilante del escritorio.</summary>
        public void RevalidateShortcuts()
        {
            bool changed = false;
            foreach (var sc in Shortcuts.ToList())
            {
                if (ShellVirtualItems.IsVirtual(sc.Path) || sc.Path.StartsWith(@"\\", StringComparison.Ordinal)) continue;   // sin tocar rutas de red (podrían bloquear la interfaz)
                string before = ShortcutVault.EffectivePath(sc);
                bool c = ShortcutVault.Resolve(sc);
                if (c)
                {
                    changed = true;
                    if (!string.Equals(before, ShortcutVault.EffectivePath(sc), StringComparison.OrdinalIgnoreCase))
                        sc.Icon = IconLoader.LoadIcon(ShortcutVault.EffectivePath(sc));
                }
            }
            if (changed)
            {
                RefreshUI();
                FenceManager.Instance.SaveLayout();
            }
        }

        private void DeleteShortcut(FenceShortcut sc)
        {
            Shortcuts.Remove(sc);
            RefreshUI();
            FenceManager.Instance.SaveLayout();
        }

        private void OpenItem(FenceShortcut sc)
        {
            try
            {
                if (ShellVirtualItems.IsVirtual(sc.Path)) { ShellVirtualItems.Open(sc.Path); return; }

                // Revalida justo antes de abrir: el usuario pudo borrar/mover el original hace un momento.
                ShortcutVault.Resolve(sc);
                string target = ShortcutVault.EffectivePath(sc);

                if (sc.IsMissing || (!File.Exists(target) && !Directory.Exists(target)))
                {
                    OfferRelink(sc);
                    return;
                }

                Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
            }
            catch (Exception ex)
            { MessageBox.Show($"Error al abrir:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        /// <summary>El acceso ya no existe: se ofrece elegir su nueva ubicación en vez de mostrar un error críptico.</summary>
        private void OfferRelink(FenceShortcut sc)
        {
            var answer = MessageBox.Show(
                $"«{sc.Name}» ya no se encuentra (¿se movió o se desinstaló?).\n\n¿Quieres elegir su nueva ubicación?",
                "Acceso no encontrado", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes) RelinkShortcut(sc, openAfter: true);
        }

        private void RelinkShortcut(FenceShortcut sc, bool openAfter)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = $"Nueva ubicación de «{sc.Name}»",
                Filter = "Todos los archivos (*.*)|*.*",
                CheckFileExists = true
            };
            if (dlg.ShowDialog() != true) return;

            sc.Path = dlg.FileName;
            sc.BackupPath = ShortcutVault.TryBackup(sc.Path);
            sc.FileId = FileIdentity.TryGetId(sc.Path);
            ShortcutVault.Resolve(sc);
            sc.Icon = IconLoader.LoadIcon(ShortcutVault.EffectivePath(sc));
            RefreshUI();
            FenceManager.Instance.SaveLayout();

            if (openAfter && !sc.IsMissing)
            {
                try { Process.Start(new ProcessStartInfo { FileName = ShortcutVault.EffectivePath(sc), UseShellExecute = true }); }
                catch (Exception ex) { Logger.Warn("No se pudo abrir el acceso reubicado", ex); }
            }
        }

        // ── Item events ────────────────────────────────────────────────────────
        private void ShortcutItem_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is FenceShortcut sc)
            {
                HideIconTip();
                var grid = FindVisualChild<Grid>(fe, "ShortcutGrid");
                if (grid != null)
                {
                    var s = FenceManager.Instance.Settings;
                    IconAnimator.Launch(grid,
                        IconAnimationModes.NormLaunch(s.IconLaunchAnim),
                        IconAnimationModes.NormHover(s.IconHoverAnim),
                        _accentColor);
                }
                OpenItem(sc);
            }
        }

        // ── Drag-out support ───────────────────────────────────────────────────
        // El candidato se fija al PULSAR (Window_PreviewMouseLeftButtonDown), no al mover: así solo se
        // arrastra el icono sobre el que realmente se pulsó, y pasar sobre iconos con el botón pulsado
        // desde otra zona (mover o redimensionar el panel) nunca inicia un arrastre accidental.
        internal const string SourceFenceFormat = "KUID.SourceFence";
        private const double DragThreshold = 6;

        private Point _dragStart;
        private FenceShortcut? _dragCandidate;
        private DependencyObject? _dragSource;

        private void ShortcutBorder_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _dragCandidate = null;
                _dragSource = null;
                return;
            }

            HideIconTip();   // botón pulsado: es un posible arrastre, el globo sobra
            if (_dragCandidate == null || _dragSource == null) return;

            // Solo el icono que se pulsó puede iniciar el arrastre (no el que haya debajo después).
            if (sender is not FrameworkElement fe || !ReferenceEquals(fe.DataContext, _dragCandidate)) return;

            var cur = e.GetPosition(this);
            if (Math.Abs(cur.X - _dragStart.X) < DragThreshold && Math.Abs(cur.Y - _dragStart.Y) < DragThreshold) return;

            var candidate = _dragCandidate;
            var source = _dragSource;
            _dragCandidate = null;
            _dragSource = null;

            try
            {
                var data = new DataObject(DataFormats.FileDrop, new[] { candidate.Path });
                data.SetData(SourceFenceFormat, this);   // permite que otro panel complete un MOVIMIENTO

                // Solo Copy|Link. Con Move, soltar el icono en una carpeta del Explorador MOVERÍA el
                // archivo real (o el .lnk del escritorio) en vez de copiarlo.
                DragDrop.DoDragDrop(source, data, DragDropEffects.Copy | DragDropEffects.Link);
            }
            catch (Exception err)
            {
                Logger.Warn("No se pudo iniciar el arrastre de un acceso.", err);
            }
            finally
            {
                // Termine donde termine el arrastre (soltado, cancelado o fuera del panel) se limpia el estado
                // y, en Auto-Roll, el panel vuelve a enrollarse si el cursor ya no está encima.
                _isDragging = false;
                HideInsertionLine();
                if (Mode == FenceMode.AutoRoll && !_isPinned) ScheduleAutoRollCollapse();
            }
        }

        private void ShortcutBorder_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is not Border border) return;

            // Fondo glass en hover
            border.Background      = new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF));
            border.BorderBrush     = new SolidColorBrush(Color.FromArgb(0x35, 0xFF, 0xFF, 0xFF));
            border.BorderThickness = new Thickness(1);

            // Animación de hover configurable (Configuración → Iconos): Zoom · Lift · Pop · Tilt · None
            var grid = FindVisualChild<Grid>(border, "ShortcutGrid");
            if (grid != null)
                IconAnimator.Hover(grid, IconAnimationModes.NormHover(FenceManager.Instance.Settings.IconHoverAnim), true);

            // Globo propio (ruta / nombre / ninguno): ver ShowIconTip
            if (border.DataContext is FenceShortcut hovered) ShowIconTip(border, hovered);

            // Glow de acento en el IconContainer
            var iconContainer = FindVisualChild<Border>(border, "IconContainer");
            if (iconContainer != null)
            {
                iconContainer.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color       = _accentColor,
                    BlurRadius  = 22,
                    ShadowDepth = 0,
                    Opacity     = 0.65
                };
            }

            var btn = FindVisualChild<Button>(border, "BtnDeleteShortcut");
            if (btn != null) btn.Visibility = Visibility.Visible;
        }

        private void ShortcutBorder_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is not Border border) return;

            border.Background      = Brushes.Transparent;
            border.BorderBrush     = Brushes.Transparent;
            border.BorderThickness = new Thickness(0);

            // Vuelta a la pose de reposo
            var grid = FindVisualChild<Grid>(border, "ShortcutGrid");
            if (grid != null)
                IconAnimator.Hover(grid, IconAnimationModes.NormHover(FenceManager.Instance.Settings.IconHoverAnim), false);

            if (ReferenceEquals(_tipTarget, border)) HideIconTip();

            // Restaurar sombra normal en IconContainer
            var iconContainer = FindVisualChild<Border>(border, "IconContainer");
            if (iconContainer != null)
            {
                iconContainer.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color       = Colors.Black,
                    BlurRadius  = 12,
                    ShadowDepth = 3,
                    Opacity     = 0.4
                };
            }

            var btn = FindVisualChild<Button>(border, "BtnDeleteShortcut");
            if (btn != null) btn.Visibility = Visibility.Collapsed;
        }

        private void BtnDeleteShortcut_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            HideIconTip();
            if (sender is Button btn && btn.DataContext is FenceShortcut sc)
                DeleteShortcut(sc);
        }

        private void Ctx_Open_Click(object sender, RoutedEventArgs e)
        {
            if (((MenuItem)sender).DataContext is FenceShortcut sc) OpenItem(sc);
        }

        private async void Ctx_EmptyRecycle_Click(object sender, RoutedEventArgs e)
        {
            if (((MenuItem)sender).DataContext is not FenceShortcut sc || !sc.IsRecycleBin) return;

            var ok = MessageBox.Show(
                "¿Vaciar la Papelera de reciclaje?\n\nSe eliminarán definitivamente todos los archivos que contiene.",
                "Vaciar Papelera", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (ok != MessageBoxResult.Yes) return;

            // Puede tardar si hay muchos archivos: fuera del hilo de interfaz.
            bool done = await System.Threading.Tasks.Task.Run(() => ShellVirtualItems.EmptyRecycleBin());

            if (done) ReloadShortcutIcon(sc);   // el icono pasa de «llena» a «vacía»
            else MessageBox.Show("No se pudo vaciar la Papelera. Inténtalo desde el Explorador de archivos.",
                                 "Vaciar Papelera", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void Ctx_Relink_Click(object sender, RoutedEventArgs e)
        {
            if (((MenuItem)sender).DataContext is FenceShortcut sc) RelinkShortcut(sc, openAfter: false);
        }

        private void Ctx_OpenLocation_Click(object sender, RoutedEventArgs e)
        {
            if (((MenuItem)sender).DataContext is not FenceShortcut sc) return;
            try
            {
                string p = ShortcutVault.EffectivePath(sc);
                if (File.Exists(p))
                    Process.Start("explorer.exe", $"/select,\"{p}\"");
                else if (Directory.Exists(p))
                    Process.Start("explorer.exe", p);
            }
            catch (System.Exception err) { Logger.Warn("No se pudo mostrar el archivo en el Explorador", err); }
        }

        private void Ctx_Rename_Click(object sender, RoutedEventArgs e)
        {
            if (((MenuItem)sender).DataContext is not FenceShortcut sc) return;
            var dlg = new RenameDialog(sc.Name) { Owner = this };
            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.NewName))
            {
                sc.Name = dlg.NewName.Trim();
                RefreshUI();
                FenceManager.Instance.SaveLayout();
            }
        }

        private void Ctx_ReloadIcon_Click(object sender, RoutedEventArgs e)
        {
            if (((MenuItem)sender).DataContext is not FenceShortcut sc) return;
            ReloadShortcutIcon(sc);
        }

        /// <summary>Reloads the icon for a shortcut. Called by DesktopWatcherService.</summary>
        public void ReloadShortcutIcon(FenceShortcut sc)
        {
            sc.Icon = IconLoader.LoadIcon(ShortcutVault.EffectivePath(sc));
            RefreshUI();
            FenceManager.Instance.SaveLayout();
        }

        private void Ctx_Delete_Click(object sender, RoutedEventArgs e)
        {
            if (((MenuItem)sender).DataContext is FenceShortcut sc)
                DeleteShortcut(sc);
        }
    }
}
