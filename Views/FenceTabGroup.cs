using KUID.Models;
using KUID.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace KUID.Views
{
    /// <summary>
    /// A window that stacks multiple FenceData panels behind a shared tab bar.
    /// Tabs appear at the top of the title area. Clicking a tab switches content.
    /// Dragging a tab out converts it back to a standalone FencePanel.
    /// </summary>
    public class FenceTabGroup : Window, IShortcutContainer
    {
        // ── Data ───────────────────────────────────────────────────────────────
        public TabGroupData GroupData { get; }
        private readonly List<FenceData> _tabs;
        private int _activeIndex = 0;

        // ── UI refs ────────────────────────────────────────────────────────────
        private StackPanel _tabBar       = new();
        private Grid       _contentArea  = new();
        private Border     _mainBorder   = new();
        private DropShadowEffect? _glowEffect;   // brillo exterior; se quita en Gaming/Ahorro
        private TextBlock  _titleText    = new();

        // Arrastre de accesos (ver FencePanel: mismo protocolo y misma protección contra mover archivos reales)
        private const double DragThreshold = 6;
        private string? _dragPath;
        private Point _dragStart;
        private WrapPanel? _currentWrap;
        private System.Windows.Documents.AdornerLayer? _insertionLayer;
        private InsertionLineAdorner? _insertionLine;
        private readonly Dictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);



        // ── Constants ─────────────────────────────────────────────────────────
        private const double TitleBarHeight = 44;
        private const double TabBarHeight   = 28;

        // ── Native ────────────────────────────────────────────────────────────
        private static readonly IntPtr HWND_BOTTOM  = new(1);
        private static readonly IntPtr HWND_TOPMOST = new(-1);
        private const uint SWP_NOMOVE     = 0x0002;
        private const uint SWP_NOSIZE     = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndAfter,
            int x, int y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int idx);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int idx, int val);

        // ── Constructor ───────────────────────────────────────────────────────
        public FenceTabGroup(TabGroupData data)
        {
            GroupData = data;
            _tabs     = data.Tabs;
            _activeIndex = Math.Clamp(data.ActiveTabIndex, 0, Math.Max(0, _tabs.Count - 1));

            Left   = data.X;
            Top    = data.Y;
            Width  = data.Width;
            Height = data.Height;
            Opacity = data.Opacity;

            WindowStyle        = WindowStyle.None;
            AllowsTransparency = true;
            Background         = Brushes.Transparent;
            ShowInTaskbar      = false;
            ResizeMode         = ResizeMode.CanResize;
            MinWidth           = 180;
            MinHeight          = 80;

            BuildUI();

            // Soltar accesos en el grupo (el Grid necesita fondo para ser "alcanzable" por el ratón).
            _contentArea.AllowDrop  = true;
            _contentArea.Background = Brushes.Transparent;
            _contentArea.PreviewDragOver += ContentArea_PreviewDragOver;
            _contentArea.DragLeave       += (_, _) => HideInsertionLine();
            _contentArea.Drop            += ContentArea_Drop;

            Loaded  += OnLoaded;
            Closed  += OnClosed;
            SizeChanged      += (_, _) => FenceManager.Instance.SaveLayout();
            LocationChanged  += (_, _) => FenceManager.Instance.SaveLayout();
        }

        // ── Build UI ──────────────────────────────────────────────────────────
        private void BuildUI()
        {
            _mainBorder = new Border
            {
                Background      = new SolidColorBrush(Color.FromArgb(0xD9, 0x0F, 0x0F, 0x1E)),
                BorderBrush     = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius    = new CornerRadius(0),
            };
            _glowEffect = new DropShadowEffect
            {
                Color = Color.FromRgb(0xA8, 0x55, 0xF7),
                BlurRadius = 40, ShadowDepth = 0, Opacity = 0.25
            };
            _mainBorder.Effect = PerformanceState.Current.VisualEffects ? _glowEffect : null;

            var outerGrid = new Grid();

            // Glass highlight
            outerGrid.Children.Add(new Border
            {
                CornerRadius    = new CornerRadius(0),
                IsHitTestVisible = false,
                Opacity         = 0.04,
                Background      = new LinearGradientBrush(Colors.White, Colors.Transparent,
                                      new Point(0, 0), new Point(1, 1))
            });

            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TitleBarHeight) });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TabBarHeight)  });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // ── Title bar ─────────────────────────────────────────────────────
            var titleBar = BuildTitleBar();
            Grid.SetRow(titleBar, 0);
            mainGrid.Children.Add(titleBar);

            // ── Tab bar ───────────────────────────────────────────────────────
            var tabBarBorder = BuildTabBar();
            Grid.SetRow(tabBarBorder, 1);
            mainGrid.Children.Add(tabBarBorder);

            // Separator
            var sep = new System.Windows.Shapes.Rectangle
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible  = false
            };
            var sepBrush = new LinearGradientBrush();
            sepBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0,   0xFF,0xFF,0xFF), 0));
            sepBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x25,0xFF,0xFF,0xFF), 0.5));
            sepBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0,   0xFF,0xFF,0xFF), 1));
            sepBrush.StartPoint = new Point(0,0);
            sepBrush.EndPoint   = new Point(1,0);
            sep.Fill = sepBrush;
            Grid.SetRow(sep, 1);
            mainGrid.Children.Add(sep);

            // ── Content area ──────────────────────────────────────────────────
            _contentArea = new Grid();
            Grid.SetRow(_contentArea, 2);
            mainGrid.Children.Add(_contentArea);

            outerGrid.Children.Add(mainGrid);
            _mainBorder.Child = outerGrid;
            Content = _mainBorder;

            RefreshContent();
        }

        // ── Title bar ─────────────────────────────────────────────────────────
        private Border BuildTitleBar()
        {
            var titleBar = new Border
            {
                CornerRadius = new CornerRadius(0),
                Background   = new LinearGradientBrush(
                    Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF),
                    Color.FromArgb(0x06, 0xFF, 0xFF, 0xFF), 90)
            };
            titleBar.MouseLeftButtonDown += TitleBar_MouseDown;

            var g = new Grid { Margin = new Thickness(14, 0, 8, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Accent dot
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 8, Height = 8,
                Fill  = new SolidColorBrush(Color.FromRgb(0xA8, 0x55, 0xF7)),
                VerticalAlignment = VerticalAlignment.Center
            };
            dot.Effect = new DropShadowEffect
            { Color = Color.FromRgb(0xA8, 0x55, 0xF7), BlurRadius = 10, ShadowDepth = 0 };
            Grid.SetColumn(dot, 0);
            g.Children.Add(dot);

            // Title — shows active tab name
            _titleText = new TextBlock
            {
                Foreground        = new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF)),
                FontWeight        = FontWeights.SemiBold,
                FontSize          = 12,
                FontFamily        = KUID.Services.FontChoices.Resolve(KUID.Services.FenceManager.Instance.Settings.DefaultTitleFont, "Segoe UI"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming      = TextTrimming.CharacterEllipsis,
                Margin            = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(_titleText, 2);
            g.Children.Add(_titleText);

            // Buttons
            var btnPanel = new StackPanel
            {
                Orientation       = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            btnPanel.Children.Add(MakeTitleBtn("➕", "Nueva pestaña",    () => AddTab()));
            btnPanel.Children.Add(MakeTitleBtn("−",  "Colapsar",         () => { }));
            btnPanel.Children.Add(MakeTitleBtn("⚙",  "Configuración",    () => { }));
            btnPanel.Children.Add(MakeTitleBtn("🗑",  "Eliminar grupo",   DeleteGroup, isDelete: true));

            Grid.SetColumn(btnPanel, 3);
            g.Children.Add(btnPanel);

            titleBar.Child = g;
            return titleBar;
        }

        // ── Tab bar ───────────────────────────────────────────────────────────
        private Border BuildTabBar()
        {
            var container = new Border
            {
                Background      = new SolidColorBrush(Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(0),
                Padding         = new Thickness(8, 0, 8, 0)
            };

            var scroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility   = ScrollBarVisibility.Disabled,
                VerticalAlignment             = VerticalAlignment.Center
            };

            _tabBar = new StackPanel
            {
                Orientation       = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            scroll.Content    = _tabBar;
            container.Child   = scroll;
            return container;
        }

        // ── Rebuild tab buttons ───────────────────────────────────────────────
        private void RefreshTabBar()
        {
            _tabBar.Children.Clear();
            for (int i = 0; i < _tabs.Count; i++)
            {
                int capturedIndex = i;
                var tab = _tabs[i];
                bool isActive = i == _activeIndex;

                var pill = new Border
                {
                    CornerRadius    = new CornerRadius(3),
                    Padding         = new Thickness(10, 3, 8, 3),
                    Margin          = new Thickness(0, 3, 4, 3),
                    Cursor          = Cursors.Hand,
                    Background      = isActive
                        ? new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF))
                        : new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
                    BorderBrush     = isActive
                        ? new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF))
                        : Brushes.Transparent,
                    BorderThickness = new Thickness(1)
                };

                var row = new StackPanel { Orientation = Orientation.Horizontal };

                // Tab accent dot (uses tab's accent color)
                var tabDot = new System.Windows.Shapes.Ellipse
                {
                    Width  = 6, Height = 6,
                    Fill   = GetTabAccentBrush(tab),
                    Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                row.Children.Add(tabDot);

                // Tab label
                var label = new TextBlock
                {
                    Text      = tab.Title,
                    Foreground = isActive
                        ? Brushes.White
                        : new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)),
                    FontSize   = 11,
                    FontFamily = KUID.Services.FontChoices.Resolve(KUID.Services.FenceManager.Instance.Settings.DefaultTitleFont, "Segoe UI"),
                    FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center,
                    MaxWidth   = 100,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                row.Children.Add(label);

                // Close tab button (hidden unless active)
                if (isActive && _tabs.Count > 1)
                {
                    var closeBtn = new TextBlock
                    {
                        Text      = " ×",
                        Foreground = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)),
                        FontSize   = 12,
                        Cursor     = Cursors.Hand,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    closeBtn.MouseLeftButtonUp += (_, e) =>
                    {
                        e.Handled = true;
                        DetachTab(capturedIndex);
                    };
                    closeBtn.MouseEnter += (_, _) =>
                        closeBtn.Foreground = Brushes.White;
                    closeBtn.MouseLeave += (_, _) =>
                        closeBtn.Foreground = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF));
                    row.Children.Add(closeBtn);
                }

                pill.Child = row;

                // Click → switch tab
                pill.MouseLeftButtonUp += (_, e) =>
                {
                    if (e.Handled) return;
                    SwitchTab(capturedIndex);
                };

                // Hover effect
                pill.MouseEnter += (_, _) =>
                {
                    if (capturedIndex != _activeIndex)
                        pill.Background = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
                };
                pill.MouseLeave += (_, _) =>
                {
                    if (capturedIndex != _activeIndex)
                        pill.Background = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF));
                };

                _tabBar.Children.Add(pill);
            }
        }

        // ── Content area ──────────────────────────────────────────────────────
        private void RefreshContent()
        {
            RefreshTabBar();

            _contentArea.Children.Clear();

            if (_tabs.Count == 0) return;

            var activeTab = _tabs[_activeIndex];
            if (activeTab == null) return;
            _titleText.Text = activeTab.Title;

            // Build a lightweight shortcut grid for the active tab
            var contentPanel = BuildTabContent(activeTab);
            _contentArea.Children.Add(contentPanel);
        }

        private UIElement BuildTabContent(FenceData tab)
        {
            _currentWrap = null;
            var scroll = new ScrollViewer
            {
                // Misma opción global que los paneles: oculta, la rueda sigue desplazando.
                VerticalScrollBarVisibility   = FenceManager.Instance.Settings.DefaultShowScrollBar
                                                    ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            var wrap = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                ItemWidth   = 72,
                ItemHeight  = 96,
                Margin      = new Thickness(6)
            };

            foreach (var sc in tab.Shortcuts ?? Enumerable.Empty<ShortcutData>())
            {
                if (sc == null) continue;
                var icon = new Border
                {
                    Width           = 52, Height = 52,
                    CornerRadius    = new CornerRadius(4),
                    Background      = new LinearGradientBrush(
                        Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF),
                        Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF),
                        new Point(0, 0), new Point(1, 1)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment   = VerticalAlignment.Top,
                    Margin          = new Thickness(0, 2, 0, 0)
                };

                // Load icon
                var img = new Image
                {
                    Width   = 36, Height = 36,
                    Stretch = Stretch.Uniform,
                    
                };
                // Icono REAL del acceso (antes se intentaba cargar la ruta del .exe/.lnk como si fuera una
                // imagen y el icono salía siempre en blanco).
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                img.Source = LoadIconCached(EffectiveTabPath(sc));

                icon.Child = img;

                var nameBlock = new TextBlock
                {
                    Text            = sc.Name,
                    Foreground      = new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF)),
                    FontSize        = 9,
                    FontFamily      = KUID.Services.FontChoices.Resolve(KUID.Services.FenceManager.Instance.Settings.DefaultLabelFont, "Segoe UI"),
                    TextWrapping    = TextWrapping.NoWrap,
                    TextAlignment   = TextAlignment.Center,
                    TextTrimming    = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    MaxHeight       = 14,
                    Width           = 62
                };

                var cell = new StackPanel
                {
                    Width               = 68,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Cursor              = Cursors.Hand
                };
                cell.Children.Add(icon);
                cell.Children.Add(nameBlock);

                cell.MouseLeftButtonUp += (_, _) =>
                {
                    try
                    {
                        if (KUID.Services.ShellVirtualItems.IsVirtual(sc.Path)) KUID.Services.ShellVirtualItems.Open(sc.Path);
                        else System.Diagnostics.Process.Start(
                            new System.Diagnostics.ProcessStartInfo
                            { FileName = EffectiveTabPath(sc), UseShellExecute = true });
                    }
                    catch (System.Exception err) { Logger.Warn("No se pudo abrir el acceso directo", err); }
                };

                // Arrastrar el icono hacia fuera / reordenarlo. El candidato se fija al PULSAR.
                cell.PreviewMouseLeftButtonDown += (_, e) =>
                {
                    _dragPath  = sc.Path;
                    _dragStart = e.GetPosition(this);
                };
                cell.MouseMove += (_, e) => BeginItemDragIfNeeded(cell, sc, e);

                wrap.Children.Add(cell);
            }

            // Drop hint
            if (tab.Shortcuts == null || tab.Shortcuts.Count == 0)
            {
                var hint = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment   = VerticalAlignment.Center
                };
                hint.Children.Add(new TextBlock
                {
                    Text = "⬇", FontSize = 22,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF))
                });
                hint.Children.Add(new TextBlock
                {
                    Text = "Arrastra accesos aquí",
                    Foreground = new SolidColorBrush(Color.FromArgb(0x35, 0xFF, 0xFF, 0xFF)),
                    FontSize = 10
                });
                return hint;
            }

            scroll.Content = wrap;
            _currentWrap = wrap;
            return scroll;
        }

        // ── Iconos ────────────────────────────────────────────────────────────
        private ImageSource? LoadIconCached(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;

            if (!_iconCache.TryGetValue(path, out var icon))
            {
                try { icon = IconLoader.LoadIcon(path); }
                catch (System.Exception err)
                {
                    Logger.Debug("No se pudo cargar el icono de un acceso del grupo.", err);
                    icon = null;
                }
                _iconCache[path] = icon;
            }
            return icon;
        }

        // ── Arrastre y soltado de accesos ─────────────────────────────────────
        public bool IsFolderPortal => false;

        /// <summary>Quita un acceso de la pestaña activa (la que se está viendo y desde la que se arrastra).</summary>
        public bool RemoveShortcutByPath(string path)
        {
            var tab = ActiveTab();
            if (tab?.Shortcuts == null) return false;

            int removed = tab.Shortcuts.RemoveAll(s => s != null && string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase));
            if (removed == 0) return false;

            RefreshContentDeferred();
            return true;
        }

        /// <summary>
        /// Reconstruye el contenido en el SIGUIENTE ciclo del Dispatcher. Hacerlo dentro del bucle de
        /// arrastre (el destino nos pide quitar el acceso mientras DoDragDrop sigue en curso) destruiría
        /// el icono que se está arrastrando en pleno arrastre.
        /// </summary>
        private void RefreshContentDeferred()
            => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(RefreshContent));

        private FenceData? ActiveTab()
            => _activeIndex >= 0 && _activeIndex < _tabs.Count ? _tabs[_activeIndex] : null;

        private bool ContainsPath(FenceData tab, string path)
            => tab.Shortcuts != null && tab.Shortcuts.Any(s => s != null && string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase));

        private void BeginItemDragIfNeeded(FrameworkElement cell, ShortcutData sc, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _dragPath = null;
                return;
            }

            // Solo el icono sobre el que se pulsó puede iniciar el arrastre.
            if (_dragPath == null || !string.Equals(_dragPath, sc.Path, StringComparison.OrdinalIgnoreCase)) return;

            var cur = e.GetPosition(this);
            if (Math.Abs(cur.X - _dragStart.X) < DragThreshold && Math.Abs(cur.Y - _dragStart.Y) < DragThreshold) return;

            _dragPath = null;

            try
            {
                var data = new DataObject(DataFormats.FileDrop, new[] { sc.Path });
                data.SetData(FencePanel.SourceFenceFormat, this);

                // Solo Copy|Link: con Move, soltar en el Explorador MOVERÍA el archivo real.
                DragDrop.DoDragDrop(cell, data, DragDropEffects.Copy | DragDropEffects.Link);
            }
            catch (System.Exception err)
            {
                Logger.Warn("No se pudo iniciar el arrastre de un acceso del grupo.", err);
            }
        }

        private bool IsOwnItemDrag(DragEventArgs e)
            => e.Data.GetDataPresent(FencePanel.SourceFenceFormat)
               && ReferenceEquals(e.Data.GetData(FencePanel.SourceFenceFormat), this);

        private void ContentArea_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (!KUID.Services.ShellVirtualItems.HasDroppable(e.Data)) return;

            e.Effects = DragDropEffects.Link;
            e.Handled = true;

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

        private void ContentArea_Drop(object sender, DragEventArgs e)
        {
            HideInsertionLine();

            try
            {
                HandleDrop(e);
            }
            catch (System.Exception err)
            {
                Logger.Error("Error al soltar elementos en un grupo de pestañas.", err);
                MessageBox.Show(
                    "No se pudieron añadir los elementos al grupo.\n\nDetalles en: " + Logger.LogFolderPath,
                    "KUID", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void HandleDrop(DragEventArgs e)
        {
            var tab = ActiveTab();
            if (tab == null) return;   // un grupo sin pestañas no tiene dónde recibir
            if (!KUID.Services.ShellVirtualItems.HasDroppable(e.Data)) return;
            string[] files = KUID.Services.ShellVirtualItems.GetDroppedPaths(e.Data);
            if (files.Length == 0) return;

            object? originObject = e.Data.GetDataPresent(FencePanel.SourceFenceFormat)
                ? e.Data.GetData(FencePanel.SourceFenceFormat)
                : null;

            // Un icono soltado sobre su propio grupo se REORDENA.
            if (ReferenceEquals(originObject, this))
            {
                ReorderDrop(tab, files[0], e);
                return;
            }

            // Desde otro panel/grupo: por defecto MUEVE el acceso (sin duplicarlo); con Ctrl lo copia.
            var origin = originObject as IShortcutContainer;
            bool copyRequested = (e.KeyStates & DragDropKeyStates.ControlKey) != 0;
            bool isMove = origin != null && !copyRequested && !origin.IsFolderPortal;

            tab.Shortcuts ??= new List<ShortcutData>();

            int changes = 0;
            foreach (var path in files)
            {
                bool nowHere = AddShortcutToTab(tab, path);
                if (nowHere) changes++;

                // Solo se quita del origen si el acceso quedó (o ya estaba) aquí: nunca se pierde uno.
                if (isMove && (nowHere || ContainsPath(tab, path)) && origin!.RemoveShortcutByPath(path))
                    changes++;
            }

            if (changes > 0)
            {
                RefreshContentDeferred();
                FenceManager.Instance.SaveLayout();
            }
        }

        /// <summary>Ruta a abrir: la original si existe; si no, la copia privada del acceso (ver ShortcutVault).</summary>
        private static string EffectiveTabPath(ShortcutData sc)
        {
            string p = sc.Path ?? string.Empty;
            if (KUID.Services.ShellVirtualItems.IsVirtual(p) || System.IO.File.Exists(p) || System.IO.Directory.Exists(p)) return p;
            if (!string.IsNullOrEmpty(sc.BackupPath) && System.IO.File.Exists(sc.BackupPath)) return sc.BackupPath!;
            return p;
        }

        private static bool AddShortcutToTab(FenceData tab, string path)
        {
            bool virt = KUID.Services.ShellVirtualItems.IsVirtual(path);
            if (!virt && !System.IO.File.Exists(path) && !System.IO.Directory.Exists(path)) return false;
            if (tab.Shortcuts!.Any(s => s != null && string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase))) return false;

            tab.Shortcuts!.Add(new ShortcutData
            {
                Name = virt ? KUID.Services.ShellVirtualItems.GetDisplayName(path) : System.IO.Path.GetFileNameWithoutExtension(path).TrimEnd(),
                Path = path,
                BackupPath = KUID.Services.ShortcutVault.TryBackup(path),
                FileId = KUID.Services.FileIdentity.TryGetId(path)
            });
            return true;
        }

        // ── Reordenar dentro de la pestaña ────────────────────────────────────
        private List<RectD>? GetItemBounds()
        {
            var wrap = _currentWrap;
            if (wrap == null) return null;

            var bounds = new List<RectD>(wrap.Children.Count);
            foreach (UIElement child in wrap.Children)
            {
                if (child is not FrameworkElement fe || fe.ActualWidth <= 0) return null;

                var r = fe.TransformToAncestor(wrap).TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
                bounds.Add(new RectD(r.Left, r.Top, r.Width, r.Height));
            }
            return bounds;
        }

        private InsertionPoint? LocateInsertion(DragEventArgs e)
        {
            var wrap = _currentWrap;
            var tab = ActiveTab();
            if (wrap == null || tab?.Shortcuts == null) return null;

            var bounds = GetItemBounds();
            if (bounds == null || bounds.Count != tab.Shortcuts.Count) return null;   // desfase: no se reordena

            var p = e.GetPosition(wrap);
            return ReorderMath.FindInsertion(bounds, p.X, p.Y);
        }

        private void ReorderDrop(FenceData tab, string path, DragEventArgs e)
        {
            if (tab.Shortcuts == null) return;

            int from = tab.Shortcuts.FindIndex(s => s != null && string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase));
            if (from < 0) return;

            var spot = LocateInsertion(e);
            if (!spot.HasValue) return;

            int to = ReorderMath.FinalIndex(from, spot.Value.Index, tab.Shortcuts.Count);
            if (to < 0 || to == from) return;   // lo soltó donde ya estaba

            var item = tab.Shortcuts[from];
            tab.Shortcuts.RemoveAt(from);
            tab.Shortcuts.Insert(to, item);

            RefreshContentDeferred();
            FenceManager.Instance.SaveLayout();
        }

        private void ShowInsertionLine(InsertionPoint point)
        {
            var wrap = _currentWrap;
            if (wrap == null) return;

            _insertionLayer ??= System.Windows.Documents.AdornerLayer.GetAdornerLayer(wrap);
            if (_insertionLayer == null) return;   // sin capa de adornos no hay indicador (el reordenado funciona igual)

            if (_insertionLine == null)
            {
                _insertionLine = new InsertionLineAdorner(wrap, Color.FromRgb(0xA8, 0x55, 0xF7));
                _insertionLayer.Add(_insertionLine);
            }

            _insertionLine.SetLine(point.LineX, point.LineTop, point.LineBottom);
        }

        private void HideInsertionLine()
        {
            if (_insertionLine == null) return;

            _insertionLayer?.Remove(_insertionLine);
            _insertionLine = null;
            _insertionLayer = null;   // la capa pertenece al contenido actual: se vuelve a pedir en el siguiente arrastre
        }

        /// <summary>Aplica el plan de rendimiento a este grupo (hoy: el brillo exterior). Nunca lanza.</summary>
        public void ApplyPerformancePlan(PerformancePlan plan)
        {
            try { _mainBorder.Effect = plan.VisualEffects ? _glowEffect : null; }
            catch (Exception ex) { Logger.Warn("No se pudo aplicar el perfil de rendimiento a un grupo de pestañas.", ex); }
        }

        // ── Tab switching (with fade animation) ───────────────────────────────
        private void SwitchTab(int index)
        {
            if (index == _activeIndex || index < 0 || index >= _tabs.Count) return;

            // Sin animaciones (Gaming/Ahorro): cambio directo, sin fundidos ni temporizadores.
            if (!PerformanceState.Current.Animations)
            {
                _activeIndex = index;
                GroupData.ActiveTabIndex = index;
                RefreshContent();
                _contentArea.Opacity = 1;
                FenceManager.Instance.SaveLayout();
                return;
            }

            // Fade out current
            var fadeOut = new DoubleAnimation(1, 0,
                new Duration(TimeSpan.FromMilliseconds(80)));
            fadeOut.Completed += (_, _) =>
            {
                _activeIndex = index;
                GroupData.ActiveTabIndex = index;
                RefreshContent();

                // Fade in new
                _contentArea.Opacity = 0;
                var fadeIn = new DoubleAnimation(0, 1,
                    new Duration(TimeSpan.FromMilliseconds(120)))
                { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                _contentArea.BeginAnimation(OpacityProperty, fadeIn);
            };
            _contentArea.BeginAnimation(OpacityProperty, fadeOut);
            FenceManager.Instance.SaveLayout();
        }

        // ── Add / remove tabs ─────────────────────────────────────────────────
        public void AddTab(FenceData? data = null)
        {
            var newTab = data ?? new FenceData
            {
                Title     = $"Pestaña {_tabs.Count + 1}",
                Shortcuts = new List<ShortcutData>()
            };
            _tabs.Add(newTab);
            SwitchTab(_tabs.Count - 1);
            FenceManager.Instance.SaveLayout();
        }

        /// <summary>
        /// Removes the tab at index and converts it to a standalone FencePanel.
        /// </summary>
        public void DetachTab(int index)
        {
            if (index < 0 || index >= _tabs.Count) return;

            var tabData = _tabs[index];
            if (tabData == null) return;

            _tabs.RemoveAt(index);
            _activeIndex = Math.Clamp(_activeIndex, 0, Math.Max(0, _tabs.Count - 1));
            GroupData.ActiveTabIndex = _activeIndex;

            // If only one tab left, dissolve the group
            if (_tabs.Count == 1)
            {
                var remaining = _tabs[0];
                if (remaining == null) return;
                _tabs.Clear();
                FenceManager.Instance.DissolveTabGroup(this, remaining);
                return;
            }
            else if (_tabs.Count == 0)
            {
                FenceManager.Instance.RemoveTabGroup(this);
                Close();
                return;
            }

            // Create standalone fence offset from current position
            tabData.X = Left + 30;
            tabData.Y = Top  + 30;
            FenceManager.Instance.CreateFenceFromTabData(tabData);

            RefreshContent();
            FenceManager.Instance.SaveLayout();
        }

        private void DeleteGroup()
        {
            var result = MessageBox.Show(
                $"¿Eliminar este grupo de {_tabs.Count} pestaña(s)?\nSe perderán todos los accesos directos.",
                "Eliminar grupo", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes) return;

            FenceManager.Instance.RemoveTabGroup(this);
            Close();
        }

        // ── Window chrome ─────────────────────────────────────────────────────
        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) return;
            if (e.LeftButton == MouseButtonState.Pressed)
            {
    DragMove();
            }
        }

        // ── Loaded ────────────────────────────────────────────────────────────
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            var hwnd = new WindowInteropHelper(this).Handle;

            int ex = GetWindowLong(hwnd, -20); // GWL_EXSTYLE
            ex |= 0x00000080 | 0x08000000;    // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
            SetWindowLong(hwnd, -20, ex);
            SnapGuard.Attach(this, hwnd);      // sin Snap de Windows: arrastrar a un borde no maximiza ni parte el grupo

            WindowsIntegrationService.ApplyGlassEffect(hwnd);
            WindowsIntegrationService.ApplyDarkTitleBar(hwnd, true);
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

            // Entrance animation (en Gaming/Ahorro aparece directamente)
            if (!PerformanceState.Current.Animations)
            {
                Opacity = GroupData.Opacity;
            }
            else
            {
                Opacity = 0;
                var fade = new DoubleAnimation(0, GroupData.Opacity,
                    new Duration(TimeSpan.FromMilliseconds(350)))
                { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                  BeginTime      = TimeSpan.FromMilliseconds(80) };
                BeginAnimation(OpacityProperty, fade);
            }
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            HideInsertionLine();
            FenceManager.Instance.RemoveTabGroup(this);
        }

        /// <summary>Hunde el grupo al fondo de la capa del escritorio (sin tocar el cristal). Lo usan los objetos decorativos.</summary>
        public void SendToDesktopBottom()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        /// <summary>Devuelve el grupo a la capa del escritorio y reaplica el cristal (tras reiniciar Explorer, reanudar…).</summary>
        public void ReassertDesktopLayer()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            WindowsIntegrationService.ReapplyGlassEffect(hwnd);
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        // ── Serialization ─────────────────────────────────────────────────────
        public TabGroupData GetGroupData()
        {
            GroupData.X              = Left;
            GroupData.Y              = Top;
            GroupData.Width          = Width;
            GroupData.Height         = Height;
            GroupData.Opacity        = Opacity;
            GroupData.ActiveTabIndex = _activeIndex;
            GroupData.Tabs           = _tabs;
            GroupData.Placement      = PlacementService.Instance.AnchorForSave(this);
            return GroupData;
        }

        // ── Peek support ──────────────────────────────────────────────────────
        public void PeekShow(Duration fadeIn)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            var anim = new DoubleAnimation(Opacity, 1.0, fadeIn)
            { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            BeginAnimation(OpacityProperty, anim);
        }

        public void PeekHide(Duration fadeOut)
        {
            var hwnd   = new WindowInteropHelper(this).Handle;
            double target = GroupData.Opacity;
            var anim = new DoubleAnimation(1.0, target, fadeOut)
            { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
            anim.Completed += (_, _) =>
            {
                SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                BeginAnimation(OpacityProperty, null);
                Opacity = target;
            };
            BeginAnimation(OpacityProperty, anim);
        }

        // ── Helpers ───────────────────────────────────────────────────────────
        private static SolidColorBrush GetTabAccentBrush(FenceData tab)
        {
            try
            {
                var raw = ColorConverter.ConvertFromString(tab.BorderColor);
                if (raw is Color c) return new SolidColorBrush(c);
            }
            catch (System.Exception err) { Logger.Debug("Color de pestaña inválido; se usa el predeterminado", err); }
            return new SolidColorBrush(Color.FromRgb(0xA8, 0x55, 0xF7));
        }

        private static Button MakeTitleBtn(string content, string tooltip,
            Action onClick, bool isDelete = false) => new Button
        {
            Content         = content,
            Width           = 24, Height = 24,
            Margin          = new Thickness(1, 0, 0, 0),
            Background      = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground      = isDelete
                ? new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0x6B, 0x6B))
                : new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)),
            Cursor          = Cursors.Hand,
            ToolTip         = tooltip,
            Command         = new RelayCommand(onClick)
        };


    }

    // ── Minimal ICommand implementation ───────────────────────────────────────
    internal class RelayCommand : System.Windows.Input.ICommand
    {
        private readonly Action _execute;
        public RelayCommand(Action execute) => _execute = execute;

        // CanExecuteChanged is required by ICommand but never fires — always enabled
        public event EventHandler? CanExecuteChanged
        {
            add    { }
            remove { }
        }

        public bool CanExecute(object? p) => true;
        public void Execute(object? p)    => _execute();
    }
}
