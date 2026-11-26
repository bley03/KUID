using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KUID.Models;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>Elemento de una galería (miniatura + nombre de archivo).</summary>
    public sealed class LibItem
    {
        public string Name { get; init; } = "";
        public ImageSource? Thumb { get; init; }
    }

    /// <summary>Un objeto colocado en el escritorio, tal como se ve en la lista.</summary>
    public sealed class PlacedItem : INotifyPropertyChanged
    {
        private string _label = "";
        public DecorItem Item { get; init; } = new();
        public ImageSource? Thumb { get; init; }
        public string Label
        {
            get => _label;
            set { _label = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// Galería de decoración: marcos y fondos de panel (con ajustes en vivo) y objetos decorativos del escritorio
    /// (con un inspector de ajustes: tamaño, rotación, opacidad, animación, resplandor…).
    /// </summary>
    public partial class DecorationWindow : Window
    {
        private static DecorationWindow? _open;

        private readonly ObservableCollection<LibItem> _frames = new();
        private readonly ObservableCollection<LibItem> _decorLib = new();
        private readonly ObservableCollection<PlacedItem> _placed = new();
        private readonly AppSettings _s = FenceManager.Instance.Settings;
        private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
        private readonly RadioButton[] _glowChips;

        private bool _loading = true;       // cargando controles: los eventos no aplican nada
        private bool _updating;             // rellenando el inspector
        private bool _building;             // reconstruyendo los botones de «Aplicar a»
        private bool _selfChange;           // el cambio lo hizo esta ventana: no hace falta refrescar la lista
        private FencePanel? _scopePanel;    // null = todos los paneles

        public static void ShowSingleton(Window? owner = null)
        {
            if (_open != null)
            {
                if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
                _open.Activate();
                return;
            }
            _open = new DecorationWindow();
            if (owner != null) _open.Owner = owner;
            _open.Show();
        }

        /// <summary>Abre la galería directamente en el objeto indicado (la usa el menú del propio objeto).</summary>
        public static void ShowObject(DecorItem item)
        {
            ShowSingleton();
            _open?.SelectObject(item);
        }

        public DecorationWindow()
        {
            InitializeComponent();
            _glowChips = new[] { RbGlow0, RbGlow1, RbGlow2, RbGlow3, RbGlow4, RbGlow5 };

            LbFrames.ItemsSource = _frames;
            LbDecor.ItemsSource = _decorLib;
            LbPlaced.ItemsSource = _placed;

            _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };

            BuildScopeChips();
            Reload();
            RefreshPlaced();

            Activated += (_, _) => { RebuildScopeChips(); if (Current != null) LoadInspector(); };
            DecorManager.Instance.ItemsChanged += OnItemsChanged;
            DecorManager.Instance.EditMode = true;                // mientras la galería está abierta se pueden mover los objetos
            DecorManager.Instance.EditModeChanged += OnEditModeChanged;
            Closed += (_, _) =>
            {
                _open = null;
                DecorManager.Instance.EditModeChanged -= OnEditModeChanged;
                DecorManager.Instance.EditMode = false;           // al cerrarla, los objetos vuelven a dejar pasar los clics
                DecorManager.Instance.ItemsChanged -= OnItemsChanged;
                if (_saveTimer.IsEnabled) { _saveTimer.Stop(); SaveNow(); }
            };
            _loading = false;
        }

        private void TgEditMode_Click(object sender, RoutedEventArgs e) =>
            DecorManager.Instance.EditMode = TgEditMode.IsChecked == true;

        private void OnEditModeChanged() => TgEditMode.IsChecked = DecorManager.Instance.EditMode;

        private void SaveNow()
        {
            FenceManager.Instance.SaveSettings();
            FenceManager.Instance.SaveLayout();
        }

        private void QueueSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void RbTab_Checked(object sender, RoutedEventArgs e)
        {
            if (GridFrames == null || GridObjects == null) return;
            bool frames = RbTabFrames.IsChecked == true;
            GridFrames.Visibility = frames ? Visibility.Visible : Visibility.Collapsed;
            GridObjects.Visibility = frames ? Visibility.Collapsed : Visibility.Visible;
        }

        // ══════════════ Galerías ══════════════
        private static void Fill(ObservableCollection<LibItem> target, string kind)
        {
            target.Clear();
            foreach (string name in SkinStore.List(kind))
                target.Add(new LibItem { Name = name, Thumb = SkinStore.LoadThumb(kind, name, 128) });
        }

        private void Reload(string? selectFrame = null, string? selectDecor = null)
        {
            bool was = _loading;
            _loading = true;
            Fill(_frames, SkinStore.SkinsKind);
            Fill(_decorLib, SkinStore.DecorKind);
            _loading = was;

            LoadFrameControls();
            if (selectFrame != null)
            {
                _loading = true;
                LbFrames.SelectedItem = _frames.FirstOrDefault(i => i.Name == selectFrame);
                _loading = was;
            }
            if (selectDecor != null) LbDecor.SelectedItem = _decorLib.FirstOrDefault(i => i.Name == selectDecor);
        }

        private static string? ImportMany(Window owner, string kind)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Elegir imágenes (PNG con transparencia, GIF animado…)",
                Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff",
                Multiselect = true
            };
            if (dlg.ShowDialog(owner) != true) return null;

            string? last = null;
            int failed = 0;
            foreach (string file in dlg.FileNames)
            {
                string? name = SkinStore.Import(file, kind);
                if (name == null) failed++; else last = name;
            }
            if (failed > 0)
                MessageBox.Show(owner, $"{failed} archivo(s) no se pudieron usar (formato no válido, vacíos o demasiado grandes; los GIF pueden pesar hasta 12 MB).",
                                "KUID", MessageBoxButton.OK, MessageBoxImage.Warning);
            return last;
        }

        // ══════════════ MARCOS Y FONDOS (todo en vivo) ══════════════
        private List<FencePanel> ScopeFences() =>
            _scopePanel == null ? FenceManager.Instance.Fences.ToList() : new List<FencePanel> { _scopePanel };

        private FencePanel? ScopeProbe() => _scopePanel ?? FenceManager.Instance.Fences.FirstOrDefault();

        private static string PanelName(FencePanel f) => string.IsNullOrWhiteSpace(f.FenceTitle) ? "(sin título)" : f.FenceTitle;

        private void BuildScopeChips()
        {
            _building = true;
            PnlScope.Children.Clear();
            var style = (Style)FindResource("ModeRb");

            var all = new RadioButton { Content = "Todos los paneles", GroupName = "scope", Style = style, Tag = null, IsChecked = _scopePanel == null };
            all.Checked += Scope_Checked;
            PnlScope.Children.Add(all);

            foreach (var f in FenceManager.Instance.Fences.ToList())
            {
                var chip = new RadioButton { Content = PanelName(f), GroupName = "scope", Style = style, Tag = f, IsChecked = ReferenceEquals(_scopePanel, f) };
                chip.Checked += Scope_Checked;
                PnlScope.Children.Add(chip);
            }
            _building = false;
        }

        private void RebuildScopeChips()
        {
            var before = _scopePanel;
            if (_scopePanel != null && !FenceManager.Instance.Fences.Contains(_scopePanel)) _scopePanel = null;
            BuildScopeChips();
            if (!ReferenceEquals(before, _scopePanel)) LoadFrameControls();
        }

        private void Scope_Checked(object sender, RoutedEventArgs e)
        {
            if (_building) return;
            _scopePanel = (sender as RadioButton)?.Tag as FencePanel;
            LoadFrameControls();
        }

        /// <summary>Muestra en los controles los valores del ámbito elegido (todos los paneles → el primero).</summary>
        private void LoadFrameControls()
        {
            bool was = _loading;
            _loading = true;

            FencePanel? f = ScopeProbe();
            string mode = FenceLook.NormSkinMode(f?.SkinMode ?? _s.DefaultSkinMode);
            RbModeStretch.IsChecked = mode == "Stretch";
            RbModeSlice.IsChecked   = mode == "Slice";
            RbModeFit.IsChecked     = mode == "Fit";
            RbModeCover.IsChecked   = mode == "Cover";
            RbModeTile.IsChecked    = mode == "Tile";

            SlSlice.Value   = FenceLook.ClampSkinSlice(f?.SkinSlice ?? _s.DefaultSkinSlice);
            SlOpacity.Value = FenceLook.ClampSkinOpacity(f?.SkinOpacity ?? _s.DefaultSkinOpacity);
            SlZoom.Value    = FenceLook.ClampSkinZoom(f?.SkinZoom ?? _s.DefaultSkinZoom);
            SlOffX.Value    = FenceLook.ClampSkinOffset(f?.SkinOffsetX ?? _s.DefaultSkinOffsetX);
            SlOffY.Value    = FenceLook.ClampSkinOffset(f?.SkinOffsetY ?? _s.DefaultSkinOffsetY);
            SlInset.Value   = FenceLook.ClampSkinInset(f?.SkinInset ?? _s.DefaultSkinInset);
            TgFlip.IsChecked = f?.SkinFlipH ?? _s.DefaultSkinFlipH;

            bool front = f?.SkinInFront ?? _s.DefaultSkinInFront;
            RbLayerBack.IsChecked = !front;
            RbLayerFront.IsChecked = front;

            string file = f?.SkinFile ?? _s.DefaultSkinFile;
            LbFrames.SelectedItem = _frames.FirstOrDefault(i => i.Name == file);

            UpdateFrameLabels();
            UpdateFrameButtons();
            _loading = was;
        }

        private void UpdateFrameLabels()
        {
            if (TbSlice == null) return;
            TbSlice.Text   = $"{SlSlice.Value:0} px";
            TbOpacity.Text = $"{SlOpacity.Value * 100:0}%";
            TbZoom.Text    = $"{SlZoom.Value * 100:0}%";
            TbOffX.Text    = $"{SlOffX.Value:0} px";
            TbOffY.Text    = $"{SlOffY.Value:0} px";
            TbInset.Text   = $"{SlInset.Value:0} px";
        }

        private void UpdateFrameButtons()
        {
            if (BtnDeleteFrame == null) return;
            BtnDeleteFrame.IsEnabled = LbFrames.SelectedItem is LibItem;
        }

        private string CurrentMode() =>
            RbModeSlice.IsChecked == true ? "Slice" : RbModeFit.IsChecked == true ? "Fit"
            : RbModeCover.IsChecked == true ? "Cover" : RbModeTile.IsChecked == true ? "Tile" : "Stretch";

        /// <summary>Aplica la imagen elegida y todos los ajustes al ámbito actual (y a los valores por defecto si son «todos»).</summary>
        private void ApplyFrame()
        {
            if (_loading) return;

            string? file = (LbFrames.SelectedItem as LibItem)?.Name;
            string mode = CurrentMode();
            bool front = RbLayerFront.IsChecked == true;
            double slice = FenceLook.ClampSkinSlice(SlSlice.Value), opacity = FenceLook.ClampSkinOpacity(SlOpacity.Value);
            double zoom = FenceLook.ClampSkinZoom(SlZoom.Value), offX = FenceLook.ClampSkinOffset(SlOffX.Value);
            double offY = FenceLook.ClampSkinOffset(SlOffY.Value), inset = FenceLook.ClampSkinInset(SlInset.Value);
            bool flip = TgFlip.IsChecked == true;

            foreach (var f in ScopeFences())
            {
                if (file != null) f.SkinFile = file;
                f.SkinMode = mode; f.SkinSlice = slice; f.SkinOpacity = opacity; f.SkinInFront = front;
                f.SkinZoom = zoom; f.SkinOffsetX = offX; f.SkinOffsetY = offY; f.SkinInset = inset; f.SkinFlipH = flip;
                f.ApplySkin();
            }

            if (_scopePanel == null)
            {
                if (file != null) _s.DefaultSkinFile = file;
                _s.DefaultSkinMode = mode; _s.DefaultSkinSlice = slice; _s.DefaultSkinOpacity = opacity; _s.DefaultSkinInFront = front;
                _s.DefaultSkinZoom = zoom; _s.DefaultSkinOffsetX = offX; _s.DefaultSkinOffsetY = offY; _s.DefaultSkinInset = inset; _s.DefaultSkinFlipH = flip;
            }

            UpdateFrameLabels();
            UpdateFrameButtons();
            QueueSave();
        }

        private void LbFrames_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateFrameButtons();
            if (!_loading && LbFrames.SelectedItem is LibItem) ApplyFrame();
        }

        private void FrameMode_Checked(object sender, RoutedEventArgs e) => ApplyFrame();
        private void FrameToggle_Click(object sender, RoutedEventArgs e) => ApplyFrame();

        private void FrameSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading) return;
            UpdateFrameLabels();
            ApplyFrame();
        }

        private void BtnImportFrame_Click(object sender, RoutedEventArgs e)
        {
            string? last = ImportMany(this, SkinStore.SkinsKind);
            if (last != null) Reload(selectFrame: last);
        }

        private void BtnDeleteFrame_Click(object sender, RoutedEventArgs e)
        {
            if (LbFrames.SelectedItem is not LibItem item) return;

            bool inUse = _s.DefaultSkinFile == item.Name || FenceManager.Instance.Fences.Any(f => f.SkinFile == item.Name);
            if (inUse)
            {
                MessageBox.Show(this, "Esa imagen está en uso por algún panel. Quita primero el marco de los paneles («Quitar marco»).",
                                "KUID", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show(this, "¿Quitar esta imagen de la galería? Se borra la copia guardada por KUID (tu archivo original no se toca).",
                                "KUID", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            SkinStore.Delete(SkinStore.SkinsKind, item.Name);
            Reload();
        }

        private void BtnClearFrame_Click(object sender, RoutedEventArgs e)
        {
            foreach (var f in ScopeFences()) { f.SkinFile = ""; f.ApplySkin(); }
            if (_scopePanel == null) _s.DefaultSkinFile = "";
            _loading = true;
            LbFrames.SelectedItem = null;
            _loading = false;
            UpdateFrameButtons();
            QueueSave();
        }

        private void BtnResetFrame_Click(object sender, RoutedEventArgs e)
        {
            _loading = true;
            RbModeStretch.IsChecked = true;
            SlSlice.Value = 24; SlOpacity.Value = 1; SlZoom.Value = 1; SlOffX.Value = 0; SlOffY.Value = 0; SlInset.Value = 0;
            TgFlip.IsChecked = false;
            RbLayerBack.IsChecked = true;
            _loading = false;
            ApplyFrame();
        }

        // ══════════════ OBJETOS DECORATIVOS ══════════════
        private DecorItem? Current => (LbPlaced.SelectedItem as PlacedItem)?.Item;

        private static string LabelFor(DecorItem it, int index) =>
            $"Objeto {index} · {it.Scale * 100:0} %" + (it.Locked ? " · 🔒" : "") + (string.IsNullOrEmpty(it.AnchorPanel) ? "" : " · 📌");

        private void OnItemsChanged()
        {
            if (!_selfChange) RefreshPlaced();
        }

        private void RefreshPlaced()
        {
            DecorItem? selected = Current;
            _placed.Clear();
            int n = 0;
            foreach (DecorItem it in DecorManager.Instance.Items)
            {
                n++;
                _placed.Add(new PlacedItem
                {
                    Item = it,
                    Thumb = SkinStore.LoadThumb(SkinStore.DecorKind, it.File, 64),
                    Label = LabelFor(it, n)
                });
            }
            LbPlaced.SelectedItem = _placed.FirstOrDefault(p => ReferenceEquals(p.Item, selected));
            UpdateDecorInfo();
            LoadInspector();
        }

        private void SelectObject(DecorItem it)
        {
            RbTabObjects.IsChecked = true;
            RefreshPlaced();
            LbPlaced.SelectedItem = _placed.FirstOrDefault(p => ReferenceEquals(p.Item, it));
        }

        private void UpdateDecorInfo()
        {
            int n = DecorManager.Instance.Items.Count;
            TbDecorInfo.Text = n == 0
                ? "Aún no hay objetos en el escritorio."
                : $"{n} objeto(s). Con el modo edición activo: arrastra para mover (se alinea con otros; Alt = sin alinear) · Ctrl+rueda: tamaño · Mayús+rueda: rotación. Fuera de la galería los clics atraviesan los objetos; mantén Ctrl para editar uno.";
        }

        private void LoadInspector()
        {
            DecorItem? it = Current;
            PnlInspector.IsEnabled = it != null;
            if (it == null) return;

            _updating = true;
            SlSize.Value = Math.Clamp(it.Scale * 100, 5, 800);
            SlRot.Value = Math.Clamp(it.Rotation, -180, 180);
            SlObjOpacity.Value = Math.Clamp(it.Opacity * 100, 5, 100);
            TgFlipH.IsChecked = it.FlipH;
            TgFlipV.IsChecked = it.FlipV;
            TgLocked.IsChecked = it.Locked;
            TgClickThrough.IsChecked = it.ClickThrough;

            RbAnimNone.IsChecked  = it.Anim == "None";
            RbAnimFloat.IsChecked = it.Anim == "Float";
            RbAnimSway.IsChecked  = it.Anim == "Sway";
            RbAnimPulse.IsChecked = it.Anim == "Pulse";
            SlAnimSpeed.Value = Math.Clamp(it.AnimSpeed, 0.25, 3);
            SlAnimAmount.Value = Math.Clamp(it.AnimAmount, 0.2, 3);

            SlGlow.Value = Math.Clamp(it.GlowBlur, 0, 24);
            SlGlowOpacity.Value = Math.Clamp(it.GlowOpacity * 100, 0, 100);
            string gc = AnimationThemes.NormalizeColor(it.GlowColor);
            foreach (var chip in _glowChips)
                chip.IsChecked = string.Equals(chip.Tag as string, gc, StringComparison.OrdinalIgnoreCase);
            if (!_glowChips.Any(c => c.IsChecked == true)) RbGlow0.IsChecked = true;

            BuildAnchorChips(it);
            SlAnchorDx.Value = Math.Clamp(it.AnchorDx, -400, 400);
            SlAnchorDy.Value = Math.Clamp(it.AnchorDy, -400, 400);
            bool attached = !string.IsNullOrEmpty(it.AnchorPanel);
            SlAnchorDx.IsEnabled = attached;
            SlAnchorDy.IsEnabled = attached;

            UpdateInspectorLabels();
            _updating = false;
        }

        /// <summary>Botones «Libre» + uno por panel; marca el panel al que está pegado el objeto.</summary>
        private void BuildAnchorChips(DecorItem it)
        {
            PnlAnchor.Children.Clear();
            var style = (Style)FindResource("ModeRb");
            FencePanel? attached = string.IsNullOrEmpty(it.AnchorPanel)
                ? null : FenceManager.Instance.Fences.FirstOrDefault(f => f.FenceId == it.AnchorPanel);

            var free = new RadioButton { Content = "Libre", GroupName = "anchor", Style = style, Tag = null, IsChecked = attached == null };
            free.Checked += Anchor_Checked;
            PnlAnchor.Children.Add(free);

            foreach (var f in FenceManager.Instance.Fences.ToList())
            {
                var chip = new RadioButton { Content = "📌 " + PanelName(f), GroupName = "anchor", Style = style, Tag = f, IsChecked = ReferenceEquals(f, attached) };
                chip.Checked += Anchor_Checked;
                PnlAnchor.Children.Add(chip);
            }
        }

        private void Anchor_Checked(object sender, RoutedEventArgs e)
        {
            if (_updating) return;
            DecorItem? it = Current;
            if (it == null) return;

            var panel = (sender as RadioButton)?.Tag as FencePanel;
            _selfChange = true;
            try
            {
                if (panel == null) DecorManager.Instance.Detach(it);
                else DecorManager.Instance.AttachTo(it, panel);
                DecorManager.Instance.Refresh(it);
            }
            finally { _selfChange = false; }

            if (LbPlaced.SelectedItem is PlacedItem p) p.Label = LabelFor(it, _placed.IndexOf(p) + 1);
            LoadInspector();
        }

        private void Anchor_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updating || _loading) return;
            DecorItem? it = Current;
            UpdateInspectorLabels();
            if (it == null || string.IsNullOrEmpty(it.AnchorPanel)) return;

            it.AnchorDx = SlAnchorDx.Value;
            it.AnchorDy = SlAnchorDy.Value;
            _selfChange = true;
            try { DecorManager.Instance.Refresh(it); }
            finally { _selfChange = false; }
        }

        private void UpdateInspectorLabels()
        {
            if (TbSize == null) return;
            TbSize.Text = $"{SlSize.Value:0} %";
            TbRot.Text = $"{SlRot.Value:0}°";
            TbObjOpacity.Text = $"{SlObjOpacity.Value:0}%";
            TbAnimSpeed.Text = $"{SlAnimSpeed.Value:0.00}×";
            TbAnimAmount.Text = $"{SlAnimAmount.Value:0.00}×";
            TbGlow.Text = $"{SlGlow.Value:0} px";
            TbGlowOpacity.Text = $"{SlGlowOpacity.Value:0}%";
            TbAnchorDx.Text = $"{SlAnchorDx.Value:0} px";
            TbAnchorDy.Text = $"{SlAnchorDy.Value:0} px";
        }

        /// <summary>Lee el inspector, lo vuelca en el objeto seleccionado y se lo aplica a su ventana en vivo.</summary>
        private void ApplyInspector()
        {
            if (_updating) return;
            DecorItem? it = Current;
            if (it == null) return;

            it.Scale = Math.Clamp(SlSize.Value / 100, 0.05, 8.0);
            it.Rotation = SlRot.Value;
            it.Opacity = Math.Clamp(SlObjOpacity.Value / 100, 0.05, 1.0);
            it.FlipH = TgFlipH.IsChecked == true;
            it.FlipV = TgFlipV.IsChecked == true;
            it.Locked = TgLocked.IsChecked == true;
            it.ClickThrough = TgClickThrough.IsChecked == true;
            it.Anim = RbAnimFloat.IsChecked == true ? "Float" : RbAnimSway.IsChecked == true ? "Sway" : RbAnimPulse.IsChecked == true ? "Pulse" : "None";
            it.AnimSpeed = SlAnimSpeed.Value;
            it.AnimAmount = SlAnimAmount.Value;
            it.GlowBlur = SlGlow.Value;
            it.GlowOpacity = SlGlowOpacity.Value / 100;
            string? color = _glowChips.FirstOrDefault(c => c.IsChecked == true)?.Tag as string;
            it.GlowColor = AnimationThemes.NormalizeColor(color).Length > 0 ? AnimationThemes.NormalizeColor(color) : "#FFFFFF";

            UpdateInspectorLabels();
            if (LbPlaced.SelectedItem is PlacedItem p) p.Label = LabelFor(it, _placed.IndexOf(p) + 1);

            _selfChange = true;
            try { DecorManager.Instance.Refresh(it); }
            finally { _selfChange = false; }
        }

        private void Insp_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updating || _loading) return;
            UpdateInspectorLabels();
            ApplyInspector();
        }

        private void Insp_Checked(object sender, RoutedEventArgs e) => ApplyInspector();
        private void Insp_Click(object sender, RoutedEventArgs e) => ApplyInspector();

        private void LbPlaced_SelectionChanged(object sender, SelectionChangedEventArgs e) => LoadInspector();

        private void BtnImportDecor_Click(object sender, RoutedEventArgs e)
        {
            string? last = ImportMany(this, SkinStore.DecorKind);
            if (last != null) Reload(selectDecor: last);
        }

        private void BtnDeleteDecor_Click(object sender, RoutedEventArgs e)
        {
            if (LbDecor.SelectedItem is not LibItem item) return;

            int used = DecorManager.Instance.CountWithFile(item.Name);
            string msg = used > 0
                ? $"Esta imagen está colocada {used} vez/veces en el escritorio. Se quitará también de allí. ¿Continuar?"
                : "¿Quitar esta imagen de la galería? (tu archivo original no se toca)";
            if (MessageBox.Show(this, msg, "KUID", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            DecorManager.Instance.RemoveAllWithFile(item.Name);
            SkinStore.Delete(SkinStore.DecorKind, item.Name);
            Reload();
        }

        private void AddSelectedDecor()
        {
            if (LbDecor.SelectedItem is not LibItem item) return;
            DecorManager.Instance.Add(item.Name);            // ItemsChanged → RefreshPlaced
            LbPlaced.SelectedIndex = _placed.Count - 1;
        }

        private void BtnAddDecor_Click(object sender, RoutedEventArgs e) => AddSelectedDecor();

        private void LbDecor_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(LbDecor, d) is ListBoxItem)
                AddSelectedDecor();
        }

        private void BtnCenterObj_Click(object sender, RoutedEventArgs e)
        {
            DecorItem? it = Current;
            if (it == null) return;
            Rect wa = SystemParameters.WorkArea;
            DecorManager.Instance.Detach(it);                       // centrar en pantalla = quedar libre
            it.CX = wa.Left + wa.Width / 2;
            it.CY = wa.Top + wa.Height / 2;
            _selfChange = true;
            try { DecorManager.Instance.Refresh(it); }
            finally { _selfChange = false; }
        }

        private void BtnDuplicate_Click(object sender, RoutedEventArgs e)
        {
            DecorItem? it = Current;
            if (it == null) return;
            DecorManager.Instance.Duplicate(it);
            LbPlaced.SelectedIndex = _placed.Count - 1;
        }

        private void BtnRemoveObj_Click(object sender, RoutedEventArgs e)
        {
            DecorItem? it = Current;
            if (it != null) DecorManager.Instance.Remove(it);
        }

        private void BtnClearDecor_Click(object sender, RoutedEventArgs e)
        {
            if (DecorManager.Instance.Items.Count == 0) return;
            if (MessageBox.Show(this, "¿Quitar todos los objetos decorativos del escritorio? (las imágenes siguen en la biblioteca)",
                                "KUID", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            DecorManager.Instance.RemoveAll();
        }
    }
}
