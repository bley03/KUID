using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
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
    public partial class FencePanel : Window, IShortcutContainer
    {
        // ── Constants ──────────────────────────────────────────────────────────
        private const double TitleBarHeight = 36;
        private const int ResizeBorder = 8;

        private const int HT_LEFT = 10;
        private const int HT_RIGHT = 11;
        private const int HT_TOP = 12;
        private const int HT_TOPLEFT = 13;
        private const int HT_TOPRIGHT = 14;
        private const int HT_BOTTOM = 15;
        private const int HT_BOTTOMLEFT = 16;
        private const int HT_BOTTOMRIGHT = 17;

        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;
        private static readonly IntPtr HWND_BOTTOM  = new IntPtr(1);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        // ── State ──────────────────────────────────────────────────────────────
        private bool _isCollapsed = false;
        private bool _isPinned = false;
        private bool _isLocked = false;
        // Estado de interacción unificado (mover / redimensionar / arrastrar iconos / menú contextual):
        // excluyentes, idempotentes y con vigilante contra estados atascados. Ver PanelInteraction.
        private readonly PanelInteraction _interaction = new PanelInteraction();

        private bool _isDragging
        {
            get => _interaction.Has(InteractionKind.DraggingItems);
            set => _interaction.Set(InteractionKind.DraggingItems, value);
        }

        private bool _isMoving
        {
            get => _interaction.Has(InteractionKind.Moving);
            set => _interaction.Set(InteractionKind.Moving, value);
        }
        private bool _isPanelDeleted = false;
        private bool _snapApplied = false;  // guards against double-snap on title-bar drag
        private bool _lastOpWasMove = false; // true when WM_MOVING fired; false when WM_SIZING fired

        // ── Folder Portal (Fences 6) ──────────────────────────────────────────
        public bool IsFolderPortal { get; set; } = false;
        public string? FolderPortalPath { get; set; } = null;
        private System.IO.FileSystemWatcher? _portalWatcher;
        private System.Threading.Timer? _portalDebounce;

        // ── AutoRoll & ContextMenu Robust State ────────────────────────────────
        private bool _isContextMenuOpen
        {
            get => _interaction.Has(InteractionKind.ContextMenu);
            set => _interaction.Set(InteractionKind.ContextMenu, value);
        }
        private bool _isAnimating = false;
        private bool _isAnimatingCollapse = false;
        private System.Windows.Threading.DispatcherTimer? _autoRollCollapseTimer;

        private bool IsCursorPhysicallyOverWindow()
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return false;
                if (GetCursorPos(out POINT pt) && GetWindowRect(hwnd, out RECT wr))
                {
                    return pt.X >= (wr.Left - 2) && pt.X <= (wr.Right + 2) &&
                           pt.Y >= (wr.Top - 2)  && pt.Y <= (wr.Bottom + 2);
                }
            }
            catch (System.Exception err) { Logger.Debug("Hit-test del cursor sobre la ventana falló", err); }
            return false;
        }

        private void SetupAutoRollTimer()
        {
            if (_autoRollCollapseTimer != null) return;
            _autoRollCollapseTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(280)
            };
            _autoRollCollapseTimer.Tick += (_, _) =>
            {
                _autoRollCollapseTimer.Stop();

                if (_isPinned || _interaction.IsBusy) return;
                if (TitleEdit != null && TitleEdit.Visibility == Visibility.Visible) return;
                if (Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed) return;
                if (IsMouseOver || (MainBorder != null && MainBorder.IsMouseOver) || IsCursorPhysicallyOverWindow()) return;

                if (Mode == FenceMode.AutoRoll && !_isPinned && !_isCollapsed)
                {
                    CollapseContent(animate: true);
                }
            };
        }

        private void ScheduleAutoRollCollapse()
        {
            SetupAutoRollTimer();
            _autoRollCollapseTimer?.Stop();
            _autoRollCollapseTimer?.Start();
        }

        public void ContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            _isContextMenuOpen = true;
            HideIconTip();
            _autoRollCollapseTimer?.Stop();
            // El panel nunca recibe foco (WS_EX_NOACTIVATE): sin esto el menú no se cierra al pulsar en el escritorio.
            if (sender is ContextMenu cm) OutsideClickCloser.Watch(cm);
        }

        public void ContextMenu_Closed(object sender, RoutedEventArgs e)
        {
            _isContextMenuOpen = false;
            if (Mode == FenceMode.AutoRoll && !_isPinned)
            {
                ScheduleAutoRollCollapse();
            }
        }

        // ── Public state accessors (used by settings dialogs) ─────────────────
        public bool IsLocked
        {
            get => _isLocked;
            set { _isLocked = value; UpdateLockUI(); }
        }
        public bool IsPinned
        {
            get => _isPinned;
            set { _isPinned = value; UpdatePinUI(); }
        }

        public void ApplyLocked() => UpdateLockUI();

        public void ApplyPin()
        {
            _autoRollCollapseTimer?.Stop();
            if (!_isPinned && Mode == FenceMode.AutoRoll)
            {
                if (!IsMouseOver && !IsCursorPhysicallyOverWindow())
                    CollapseContent(animate: true);
            }
            else if (_isPinned && _isCollapsed)
            {
                ExpandContent(animate: true);
            }
        }

        // ── Show/Hide Title ────────────────────────────────────────────────────
        // Preferencias globales de botones (las fija ApplyButtonVisibility). Antes se perdían: al
        // mostrar el panel, ApplyShowTitle forzaba visibles candado/pin/minimizar/ajustes.
        private TitleButtons _titleButtonPrefs = new TitleButtons(true, true, true, true, true);

        private bool _titleInsetHooked;

        /// <summary>
        /// El título ocupa toda la barra (no solo el hueco entre acento y botones), así "Centro"
        /// es el centro real del panel. Los márgenes se calculan según el ancho de los botones.
        /// </summary>
        private void UpdateTitleInset()
        {
            if (TitleHost == null || TitleButtonsHost == null) return;
            double btn   = TitleButtonsHost.Visibility == Visibility.Visible ? TitleButtonsHost.ActualWidth : 0;
            double left  = 16 + FrameLeftReserve; // barra de acento + separación (+ «K» del marco)
            double right = btn > 0 ? btn + 4 : 4;

            if (FenceLook.NormH(TitleAlign) == "Center")
            {
                // Margen simétrico; +4 compensa el Margin(10,0,6,0) asimétrico del Grid padre.
                double m = Math.Max(left, right);
                TitleHost.Margin = new Thickness(m, 0, m + 4, 0);
            }
            else
            {
                TitleHost.Margin = new Thickness(left, 0, right, 0);
            }
        }

        public void ApplyShowTitle()
        {
            if (TitleText == null) return;

            if (ShowTitle)
            {
                // Restore full title bar height
                TitleBar.Height = double.NaN;
                TitleText.Visibility = Visibility.Visible;
            }
            else
            {
                // Collapse title bar to a thin drag strip (4 px)
                TitleBar.Height = 4;
                TitleText.Visibility = Visibility.Collapsed;
            }

            RefreshTitleButtons();
        }

        /// <summary>Visibilidad real de los botones = preferencias del usuario + barra de título visible u oculta.</summary>
        private void RefreshTitleButtons()
        {
            if (BtnLock == null) return;   // aún no se ha construido la interfaz

            var v = TitleButtons.Resolve(ShowTitle, _titleButtonPrefs);
            BtnLock.Visibility        = v.Lock     ? Visibility.Visible : Visibility.Collapsed;
            BtnPin.Visibility         = v.Pin      ? Visibility.Visible : Visibility.Collapsed;
            BtnCollapse.Visibility    = v.Collapse ? Visibility.Visible : Visibility.Collapsed;
            BtnSettings.Visibility    = v.Settings ? Visibility.Visible : Visibility.Collapsed;
            BtnDeletePanel.Visibility = v.Delete   ? Visibility.Visible : Visibility.Collapsed;
        }

        // ── Rendimiento (Fase 5) ───────────────────────────────────────────────
        private bool _animPausedByPlan;     // hay una animación elegida que está en pausa por el perfil
        private bool _portalPausedByPlan;   // el portal no está vigilando carpeta por el perfil

        /// <summary>
        /// Aplica el plan de rendimiento a este panel: efecto de brillo, animación temática y vigilancia del portal.
        /// Idempotente. Nunca lanza: un fallo aquí no debe afectar a las funciones del panel.
        /// </summary>
        /// <summary>Identificador estable del panel (se guarda en el layout). Los objetos decorativos lo usan para seguirlo.</summary>
        public string FenceId { get; private set; } = Guid.NewGuid().ToString("N");
        /// <summary>Id de receta KUID FX opcional persistido con este Fence.</summary>
        public string FxRecipeId { get; private set; } = string.Empty;
        /// <summary>Configuración de este destino Fence; la definición de receta sigue compartida.</summary>
        public FxEffectSettings FxConfiguration { get; private set; } = new();

        /// <summary>Assigns an internal built-in FX recipe to this Fence and persists it in the current layout.</summary>
        public bool SetFxRecipe(string? recipeId)
        {
            string normalized = recipeId?.Trim() ?? string.Empty;
            if (normalized.Length > 0 && !FxLibrary.TryGetBuiltin(normalized, out _))
                return false;
            FxEffectSettings updated = FxConfiguration.Copy();
            if (normalized.Length > 0)
            {
                updated.RecipeId = normalized;
                updated.Enabled = true;
            }
            else
            {
                // Disable without forgetting the selected recipe or its customization.
                updated.Enabled = false;
            }
            return SetFxConfiguration(updated);
        }

        public bool SetFxConfiguration(FxEffectSettings? configuration)
        {
            if (configuration == null) return false;
            FxEffectSettings updated = configuration.Copy();
            updated.Sanitize();
            if (updated.Enabled && !FxLibrary.TryGetBuiltin(updated.RecipeId, out _)) return false;
            string key = updated.ConfigurationKey();
            if (FxConfiguration.ConfigurationKey() == key) return true;

            FxConfiguration = updated;
            FxRecipeId = updated.RecipeId;
            StopAnimation();
            var service = (Application.Current as App)?.FxPanelEffects;
            if (IsLoaded && service != null)
                service.RegisterFence(this, PanelFxVisual, FxConfiguration);

            FenceManager.Instance.SaveLayout();
            return true;
        }

        // ── Aspecto: alineación de iconos, etiquetas, borde y barra de título ─────────────────
        public static readonly DependencyProperty LabelModeProperty = DependencyProperty.Register(
            nameof(LabelMode), typeof(string), typeof(FencePanel), new PropertyMetadata("Always"));
        public static readonly DependencyProperty IconHAlignmentProperty = DependencyProperty.Register(
            nameof(IconHAlignment), typeof(HorizontalAlignment), typeof(FencePanel), new PropertyMetadata(HorizontalAlignment.Left));
        public static readonly DependencyProperty IconVAlignmentProperty = DependencyProperty.Register(
            nameof(IconVAlignment), typeof(VerticalAlignment), typeof(FencePanel), new PropertyMetadata(VerticalAlignment.Top));

        /// <summary>Always / Hover / Hidden (la plantilla de los iconos lo lee con un binding).</summary>
        public string LabelMode
        {
            get => (string)GetValue(LabelModeProperty);
            set => SetValue(LabelModeProperty, FenceLook.NormLabel(value));
        }
        public HorizontalAlignment IconHAlignment { get => (HorizontalAlignment)GetValue(IconHAlignmentProperty); set => SetValue(IconHAlignmentProperty, value); }
        public VerticalAlignment   IconVAlignment { get => (VerticalAlignment)GetValue(IconVAlignmentProperty);   set => SetValue(IconVAlignmentProperty, value); }

        private string _iconAlign = "Left", _iconVAlign = "Top";
        public string IconAlign  { get => _iconAlign;  set { _iconAlign  = FenceLook.NormH(value); IconHAlignment = ToH(_iconAlign); } }
        public string IconVAlign { get => _iconVAlign; set { _iconVAlign = FenceLook.NormV(value); IconVAlignment = ToV(_iconVAlign); } }

        public string TitleAlign     { get; set; } = "Left";
        public double TitleFontSize  { get; set; } = FenceLook.DefaultTitleSize;
        public string TitleWeight    { get; set; } = "Medium";
        public string TitleFont      { get; set; } = "";
        public string LabelFont      { get; set; } = "";
        private string _appliedLabelFont = "";
        public string TitleTextColor { get; set; } = "";
        public bool   ShowAccentBar  { get; set; } = true;
        public bool   ShowScrollBar  { get; set; } = false;
        public double PanelBorderWidth  { get; set; } = 1.0;
        public double PanelCornerRadius { get; set; } = 0.0;

        private static HorizontalAlignment ToH(string v) => FenceLook.NormH(v) switch
        { "Center" => HorizontalAlignment.Center, "Right" => HorizontalAlignment.Right, _ => HorizontalAlignment.Left };

        private static VerticalAlignment ToV(string v) => FenceLook.NormV(v) switch
        { "Center" => VerticalAlignment.Center, "Bottom" => VerticalAlignment.Bottom, _ => VerticalAlignment.Top };

        private static FontWeight ToWeight(string v) => FenceLook.NormWeight(v) switch
        { "Normal" => FontWeights.Normal, "SemiBold" => FontWeights.SemiBold, "Bold" => FontWeights.Bold, _ => FontWeights.Medium };

        // ── Peek state ─────────────────────────────────────────────────────────
        private bool   _isPeeking         = false;
        private double _opacityBeforePeek = 1.0;

        // ── Accent color (per-fence glow + dot) ────────────────────────────────
        private Color _accentColor = Color.FromRgb(0x5B, 0x9C, 0xF6); // Fences 6 blue

        // Tinte de acento que puso ApplyAccentColor en el borde (null = el borde lo eligió el usuario
        // y NO debe retintarse jamás). Antes, ApplyAccentColor pisaba SIEMPRE el borde en Window_Loaded
        // y el siguiente guardado escribía ese tinte en disco, perdiendo el color elegido.
        private Color? _autoBorderTint;

        // ── Constructor ────────────────────────────────────────────────────────
        public FencePanel(FenceData data)
        {
            InitializeComponent();
            ApplyData(data);
        }

        private void ApplyData(FenceData d)
        {
            FenceTitle = d.Title;
            TitleText.Text = d.Title;
            TitleEdit.Text = d.Title;
            Left = d.X; Top = d.Y;
            Width = d.Width;
            // FIX 3: Persist the custom expanded height
            _expandedHeight = d.IsCollapsed ? d.Height > TitleBarHeight ? d.Height : 320 : d.Height;
            Height = d.Height;
            Opacity = d.Opacity;
            Mode = d.Mode;
            IconSize = d.IconSize;
            _isCollapsed = d.IsCollapsed;
            _isLocked = d.IsLocked;
            _isPinned = d.IsPinned;
            _frameStyle = FrameKinds.Norm(d.FrameStyle);
            _frameColor = d.FrameColor ?? "";
            ShowTitle = d.ShowTitle;
            // Si el id guardado ya lo tiene otro panel (p. ej. un panel duplicado), se conserva el id nuevo recién generado.
            if (!string.IsNullOrWhiteSpace(d.Id) && !FenceManager.Instance.Fences.Any(f => !ReferenceEquals(f, this) && f.FenceId == d.Id))
                FenceId = d.Id;
            FxConfiguration = d.FxConfiguration?.Copy() ?? new FxEffectSettings
            {
                Enabled = !string.IsNullOrWhiteSpace(d.FxRecipeId),
                RecipeId = d.FxRecipeId?.Trim() ?? string.Empty
            };
            FxConfiguration.Sanitize();
            FxRecipeId = FxConfiguration.RecipeId;
            BorderFx = d.BorderFx?.Copy() ?? new FxBorderSettings();
            BorderFx.Sanitize();
            BorderFx.Enabled = false;   // «Efecto de borde» antiguo retirado: lo reemplaza el borde animado (Acabados de color)
            IconAlign = d.IconAlign; IconVAlign = d.IconVAlign; LabelMode = d.LabelMode;
            PanelBorderWidth = d.BorderWidth; PanelCornerRadius = d.CornerRadius;
            TitleAlign = FenceLook.NormH(d.TitleAlign); TitleFontSize = d.TitleFontSize;
            TitleWeight = FenceLook.NormWeight(d.TitleWeight); TitleTextColor = d.TitleTextColor ?? string.Empty;
            TitleFont = FenceLook.NormFont(d.TitleFont); LabelFont = FenceLook.NormFont(d.LabelFont);
            ShowAccentBar = d.ShowAccentBar;
            ShowScrollBar = d.ShowScrollBar;
            SkinFile = SkinStore.SafeName(d.SkinFile); SkinMode = FenceLook.NormSkinMode(d.SkinMode);
            SkinSlice = FenceLook.ClampSkinSlice(d.SkinSlice); SkinOpacity = FenceLook.ClampSkinOpacity(d.SkinOpacity);
            SkinInFront = d.SkinInFront;
            SkinZoom = FenceLook.ClampSkinZoom(d.SkinZoom); SkinOffsetX = FenceLook.ClampSkinOffset(d.SkinOffsetX);
            SkinOffsetY = FenceLook.ClampSkinOffset(d.SkinOffsetY); SkinInset = FenceLook.ClampSkinInset(d.SkinInset);
            SkinFlipH = d.SkinFlipH;
            ApplyLook(refreshIcons: false);
            ApplySkin();
            AnimationTheme = d.AnimationTheme ?? "none";
            AnimationColor = AnimationThemes.NormalizeColor(d.AnimationColor);
            AnimationSpeed = AnimationThemes.ClampSpeed(d.AnimationSpeed);
            AnimationDensity = AnimationThemes.ClampDensity(d.AnimationDensity);
            AnimationBrightness = AnimationThemes.ClampBrightness(d.AnimationBrightness);
            AnimationLayerColors = AnimationThemes.NormalizeColorList(d.AnimationLayerColors);
            AnimationSize = AnimationThemes.ClampSize(d.AnimationSize);
            AnimationWind = AnimationThemes.ClampWind(d.AnimationWind);

            // El fondo respeta la opacidad guardada (solo hay un suelo mínimo para que el panel siga
            // recibiendo clics). Antes se forzaba el alfa a 0xD2 (82 %), anulando la opacidad elegida.
            TrySetBrush(b => MainBorder.Background = b, d.BackgroundColor, "#D20A0A18", ColorMath.MinBackgroundAlpha);
            TrySetBrush(b => MainBorder.BorderBrush = b, d.BorderColor, ColorMath.FactoryBorderColor);
            TrySetBrush(b => TitleBar.Background = b, d.TitleColor, "#FF0C0C1E");

            // Solo el borde de fábrica sigue al color de acento; uno personalizado se conserva tal cual.
            _autoBorderTint = ColorMath.IsFactoryBorder(d.BorderColor) && MainBorder.BorderBrush is SolidColorBrush loadedBorder
                ? loadedBorder.Color
                : (Color?)null;
            ApplyColorFinish();

            IsFolderPortal = d.IsFolderPortal;
            FolderPortalPath = d.FolderPortalPath;

            if (IsFolderPortal && !string.IsNullOrWhiteSpace(FolderPortalPath) && System.IO.Directory.Exists(FolderPortalPath))
            {
                SetupFolderPortal(FolderPortalPath);
            }
            else
            {
                bool vaultChanged = false;
                foreach (var s in d.Shortcuts)
                {
                    var fs = new FenceShortcut { Name = s.Name, Path = s.Path, BackupPath = s.BackupPath ?? string.Empty, FileId = s.FileId ?? string.Empty };
                    // Versiones anteriores guardaban el aviso «⚠ » dentro del nombre: se limpia.
                    if (fs.Name.StartsWith("⚠ ", StringComparison.Ordinal)) { fs.Name = fs.Name.Substring(2); vaultChanged = true; }
                    vaultChanged |= ShortcutVault.Resolve(fs);   // reubica si cambió el escritorio y crea la copia privada
                    fs.Icon = IconLoader.LoadIcon(ShortcutVault.EffectivePath(fs));
                    Shortcuts.Add(fs);
                }
                // Las reubicaciones y copias nuevas se guardan con el siguiente guardado (automático o por cambio):
                // guardar aquí, a mitad de la carga, podría escribir un layout con paneles aún sin crear.
                _ = vaultChanged;
            }

            RefreshUI();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            SetupDesktopStyle();
            ApplyIconSize();
            ApplyMode();
            UpdateLockUI();
            ApplyAccentColor(_accentColor);
            ApplyShowTitle();
            ApplyAnimation(AnimationTheme);
            ApplyPerformancePlan(PerformanceState.Current);
            (Application.Current as App)?.FxPanelEffects?.RegisterFence(this, PanelFxVisual, FxConfiguration);
            MainGrid.SizeChanged += (_, _) =>
            {
                // El efecto de borde se adapta al tamaño: al cambiar de grupo de perímetro se reajusta la cantidad de partículas.
                int bucket = FxBorderSettings.SizeBucket(MainGrid.ActualWidth, MainGrid.ActualHeight);
                if (bucket == _borderSizeBucket) return;
                _borderSizeBucket = bucket;
                if (BorderFx.Enabled) ApplyBorderFx();
            };
            ApplyBorderFx();
        }

        // ── Efecto de borde (independiente del tema animado) ───────────────────
        /// <summary>Configuración del efecto de borde de este panel.</summary>
        public FxBorderSettings BorderFx { get; private set; } = new FxBorderSettings();
        private int _borderSizeBucket;

        /// <summary>Cambia el efecto de borde (sin tocar el tema animado) y lo guarda.</summary>
        public void SetBorderFx(FxBorderSettings? settings)
        {
            if (settings == null) return;
            FxBorderSettings updated = settings.Copy();
            updated.Sanitize();
            BorderFx = updated;
            ApplyBorderFx();
            FenceManager.Instance.SaveLayout();
        }

        /// <summary>Vuelve a aplicar el borde (p. ej. cuando cambió el color del borde del panel y el color es automático).</summary>
        public void RefreshBorderFx() => ApplyBorderFx();

        /// <summary>Color automático del borde: el del marco del panel; si es muy oscuro se usa el acento para que se vea.</summary>
        private string AutoBorderEffectColor()
        {
            Color c = MainBorder.BorderBrush is SolidColorBrush brush ? brush.Color : _accentColor;
            double luma = 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
            if (luma < 70) c = _accentColor;
            return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }

        private void ApplyBorderFx()
        {
            if (!IsLoaded) return;
            RefreshHudColor();
            (Application.Current as App)?.FxPanelEffects?.RegisterBorder(this, PanelBorderFxVisual, BorderFx, AutoBorderEffectColor());
        }

        /// <summary>Apply accent color to the accent bar, glow and border.</summary>
        public void ApplyAccentColor(Color c)
        {
            _accentColor = c;

            // Accent bar (left side of title bar — Fences 6 style)
            if (AccentBar != null)
                AccentBar.Fill = new SolidColorBrush(c);

            // Panel outer glow — PanelGlow now lives on the outer Grid wrapper
            if (PanelGlow != null)
            {
                PanelGlow.Color   = c;
                PanelGlow.Opacity = 0.18;
            }

            // Border tint — very subtle. Solo si el borde sigue siendo el automático: un borde elegido
            // por el usuario (o editado en vivo desde la configuración) jamás se sobrescribe.
            var tint = Color.FromArgb(0x28, c.R, c.G, c.B);
            if (_autoBorderTint.HasValue
                && MainBorder.BorderBrush is SolidColorBrush current
                && current.Color == _autoBorderTint.Value)
            {
                MainBorder.BorderBrush = new SolidColorBrush(tint);
                _autoBorderTint = tint;
            }
        }

        // ── Desktop style ──────────────────────────────────────────────────────
        private void SetupDesktopStyle()
        {
            var helper = new WindowInteropHelper(this);
            helper.EnsureHandle();
            IntPtr hwnd = helper.Handle;

            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            ex |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            SetWindowLong(hwnd, GWL_EXSTYLE, ex);

            HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
            SnapGuard.Attach(this, hwnd);      // sin Snap de Windows: arrastrar a un borde no maximiza ni parte el panel
            // Apply best available glass effect (Acrylic on Win11, BlurBehind on Win10)
            WindowsIntegrationService.ApplyGlassEffect(hwnd);
            // Dark title bar chrome
            WindowsIntegrationService.ApplyDarkTitleBar(hwnd,
                WindowsIntegrationService.Instance.IsDarkMode);
            PushToBottom(hwnd);
            // Reload icons at correct DPI when window moves to a different-DPI monitor
            this.DpiChanged += (_, _) =>
            {
                foreach (var sc in Shortcuts)
                    sc.Icon = IconLoader.LoadIcon(sc.Path);
                RefreshUI();
            };

            ApplyTitleIconStyle();
            ApplyPanelFrame();
            ApplyTitleButtonsAutoHide();
            ApplyRestMode();

            // ── Animación de entrada ──────────────────────────────────────────
            PlayEntranceAnimation();
        }

        // ── Modo ahorro de animaciones y botones de título que se ocultan ──────
        /// <summary>Reaplica el modo ahorro (Configuración → Rendimiento) a la capa de partículas en marcha.</summary>
        public void ApplyEnergySaver() =>
            _fxOverlay?.SetEnergySaver(FenceManager.Instance.Settings.AnimationIdleSleep);

        /// <summary>Muestra u oculta los botones de la barra de título según el ajuste y si el ratón está encima.</summary>
        public void ApplyTitleButtonsAutoHide()
        {
            bool hide = FenceManager.Instance.Settings.AutoHideTitleButtons && !IsMouseOver;
            TitleButtonsHost.BeginAnimation(UIElement.OpacityProperty, null);   // suelta cualquier fundido en curso
            TitleButtonsHost.Opacity = hide ? 0.0 : 1.0;
        }

        private void Window_MouseEnter(object sender, MouseEventArgs e)
        {
            _fxOverlay?.Poke();
            FadeTitleButtons(1.0);
            RestReveal();
        }

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            if (FenceManager.Instance.Settings.AutoHideTitleButtons) FadeTitleButtons(0.0);
            (_fxOverlay as FxOverlay)?.OnPointerLeave();
            RestScheduleHide();
        }

        // ── Globo de los iconos (propio) ────────────────────────────────────────
        // El servicio de globos de WPF reutiliza el globo abierto y, al pasar rápido de un icono a otro, dejaba el texto del
        // primero. Este es un único Popup que se re-apunta al instante en cada MouseEnter: el texto siempre es el del icono
        // bajo el ratón. Tras cerrarse, durante 300 ms el siguiente icono lo muestra sin esperar (como el de Windows).
        private System.Windows.Controls.Primitives.Popup? _iconTip;
        private TextBlock? _iconTipText;
        private System.Windows.Threading.DispatcherTimer? _iconTipTimer;
        private Border? _tipTarget;
        private DateTime _iconTipClosedAt = DateTime.MinValue;
        private const int IconTipDelayMs = 450;
        private const int IconTipChainMs = 300;

        private void EnsureIconTip()
        {
            if (_iconTip != null) return;
            _iconTipText = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 460
            };
            var box = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x10, 0x10, 0x20)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x25, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 4, 8, 5),
                IsHitTestVisible = false,
                Child = _iconTipText
            };
            _iconTip = new System.Windows.Controls.Primitives.Popup
            {
                AllowsTransparency = true,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
                VerticalOffset = 4,
                PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade,
                Child = box
            };
        }

        private void ShowIconTip(Border target, FenceShortcut sc)
        {
            var s = FenceManager.Instance.Settings;
            string? text = IconTooltipModes.TextFor(IconTooltipModes.Resolve(s.IconTooltipMode, s.ShowPathTooltip), sc.Name, sc.Path);

            _iconTipTimer?.Stop();
            _iconTipTimer = null;
            _tipTarget = target;

            if (text == null) { HideIconTip(); return; }
            EnsureIconTip();

            bool openNow = _iconTip!.IsOpen || (DateTime.UtcNow - _iconTipClosedAt).TotalMilliseconds < IconTipChainMs;
            if (openNow) { OpenIconTipAt(target, text); return; }

            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(IconTipDelayMs) };
            _iconTipTimer = timer;
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (!ReferenceEquals(_iconTipTimer, timer)) return;
                _iconTipTimer = null;
                if (ReferenceEquals(_tipTarget, target) && target.IsMouseOver) OpenIconTipAt(target, text);
            };
            timer.Start();
        }

        private void OpenIconTipAt(Border target, string text)
        {
            _iconTipText!.Text = text;
            _iconTip!.IsOpen = false;            // re-apunta al icono actual en el acto (reposiciona el Popup)
            _iconTip.PlacementTarget = target;
            _iconTip.IsOpen = true;
        }

        private void HideIconTip()
        {
            _iconTipTimer?.Stop();
            _iconTipTimer = null;
            _tipTarget = null;
            if (_iconTip != null && _iconTip.IsOpen)
            {
                _iconTip.IsOpen = false;
                _iconTipClosedAt = DateTime.UtcNow;
            }
        }

        // ── Visibilidad en reposo: Normal / Fantasma / Barra limpia ────────────
        private System.Windows.Threading.DispatcherTimer? _restTimer;
        // Tiempo con el ratón fuera antes de atenuar: configurable (Configuración → Comportamiento).
        private static double RestDelaySeconds =>
            RestModes.ClampRestDelay(FenceManager.Instance.Settings.GhostDelaySeconds);

        private static string CurrentRestMode => RestModes.Norm(FenceManager.Instance.Settings.RestMode);

        private UIElement? RestElement(string mode) =>
            mode == RestModes.Ghost ? MainBorder : (mode == RestModes.CleanTitle ? TitleBar : null);

        /// <summary>Reaplica el modo de visibilidad en reposo (al cargar y al cambiarlo en Configuración → Comportamiento → Visibilidad en reposo).</summary>
        public void ApplyRestMode()
        {
            StopRestTimer();
            foreach (UIElement el in new UIElement[] { MainBorder, TitleBar })
            {
                el.BeginAnimation(UIElement.OpacityProperty, null);
                el.Opacity = 1.0;
            }
            if (_hudFrame != null)
            {
                _hudFrame.BeginAnimation(UIElement.OpacityProperty, null);
                _hudFrame.Opacity = 1.0;
            }
            _restRevealed = true;
            _restInvisible = false;
            _fxOverlay?.Suspend(false);
            if (CurrentRestMode != RestModes.Normal && !IsMouseOver) FadeRest(false, instant: true);
            UpdateRestWatcher();
        }

        private void FadeRest(bool visible, bool instant = false)
        {
            string mode = CurrentRestMode;
            UIElement? el = RestElement(mode);
            if (el == null) return;

            // Fantasma deja un mínimo visible (y que el panel siga recibiendo el ratón); la barra limpia se oculta del todo.
            double rest = mode == RestModes.Ghost ? RestModes.ClampGhost(FenceManager.Instance.Settings.GhostRestOpacity) : 0.0;
            double to   = visible ? 1.0 : rest;

            _restRevealed  = visible;
            _restInvisible = !visible && mode == RestModes.Ghost && RestModes.IsInvisible(rest);
            _fxOverlay?.Suspend(_restInvisible);   // invisible: ni se ve ni debe gastar GPU

            double from = el.Opacity;                         // valor actual (incluye una animación en curso)
            FadeFrameWithRest(mode, from, to, visible, instant);
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.Opacity = to;
            if (instant || !PerformanceState.Current.Animations) return;

            el.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(visible ? 140 : 450)))
                { FillBehavior = FillBehavior.Stop });
        }

        /// <summary>
        /// El marco nuevo (HUD, Neón, Cristal…) es HERMANO de MainBorder en el Grid, no hijo, así que no hereda su opacidad:
        /// en modo Fantasma se atenúa aparte y a la vez para que el panel quede realmente invisible en reposo.
        /// </summary>
        private void FadeFrameWithRest(string mode, double from, double to, bool visible, bool instant)
        {
            if (_hudFrame == null || mode != RestModes.Ghost) return;
            _hudFrame.BeginAnimation(UIElement.OpacityProperty, null);
            _hudFrame.Opacity = to;
            if (instant || !PerformanceState.Current.Animations) return;
            _hudFrame.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(visible ? 140 : 450)))
                { FillBehavior = FillBehavior.Stop });
        }

        private void RestReveal()
        {
            StopRestTimer();
            if (CurrentRestMode != RestModes.Normal) FadeRest(true);
        }

        private void RestScheduleHide()
        {
            if (CurrentRestMode == RestModes.Normal) return;
            StopRestTimer();
            _restTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(0.05, RestDelaySeconds)) };
            _restTimer.Tick += (_, _) =>
            {
                if (IsMouseOver) { StopRestTimer(); return; }
                if (_interaction.IsBusy) return;   // moviendo, arrastrando o con un menú abierto: se reintenta en el siguiente tick
                StopRestTimer();
                FadeRest(false);
            };
            _restTimer.Start();
        }

        private void StopRestTimer()
        {
            _restTimer?.Stop();
            _restTimer = null;
        }

        // Fantasma muy tenue (<5 %, sobre todo 0 %): una ventana en capas sin alfa deja pasar el ratón y nunca recibiría MouseEnter.
        // Mientras el panel esté así se vigila la posición del cursor desde fuera (10 Hz, una comparación de rectángulos).
        private System.Windows.Threading.DispatcherTimer? _restWatcher;
        private bool _restRevealed = true;       // estado lógico: true = visible
        private bool _restInvisible;             // Fantasma al ~0 %: las animaciones están en pausa
        private DateTime _restOutsideSince = DateTime.MinValue;

        private void UpdateRestWatcher()
        {
            bool need = CurrentRestMode == RestModes.Ghost
                        && RestModes.NeedsCursorWatch(RestModes.ClampGhost(FenceManager.Instance.Settings.GhostRestOpacity));
            if (!need) { StopRestWatcher(); return; }
            if (_restWatcher != null) return;

            _restWatcher = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _restWatcher.Tick += (_, _) => RestWatcherTick();
            _restWatcher.Start();
        }

        private void RestWatcherTick()
        {
            if (!IsLoaded || !IsVisible) return;

            if (IsCursorPhysicallyOverWindow())
            {
                _restOutsideSince = DateTime.MinValue;
                if (!_restRevealed) FadeRest(true);
                return;
            }

            if (!_restRevealed) return;
            if (_restOutsideSince == DateTime.MinValue) _restOutsideSince = DateTime.UtcNow;
            if ((DateTime.UtcNow - _restOutsideSince).TotalSeconds >= RestDelaySeconds && !_interaction.IsBusy)
                FadeRest(false);
        }

        private void StopRestWatcher()
        {
            _restWatcher?.Stop();
            _restWatcher = null;
            _restOutsideSince = DateTime.MinValue;
        }

        private void FadeTitleButtons(double to)
        {
            if (Math.Abs(TitleButtonsHost.Opacity - to) < 0.01) return;
            TitleButtonsHost.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(to, TimeSpan.FromMilliseconds(to > 0 ? 120 : 220)));
        }

        /// <summary>Devuelve el panel a lo más bajo de la capa del escritorio (los objetos decorativos lo usan para quedar por encima).</summary>
        public void SendToDesktopBottom()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) PushToBottom(hwnd);
        }

        private static void PushToBottom(IntPtr hwnd) =>
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

        /// <summary>
        /// Devuelve el panel a la capa del escritorio y reaplica el efecto de cristal. Se llama tras
        /// reiniciar Explorer, reanudar el sistema o desbloquear la sesión, momentos en que Windows
        /// puede alterar el orden de las ventanas o reiniciar la composición.
        /// </summary>
        public void ReassertDesktopLayer()
        {
            if (_isPeeking) return;   // un Peek en curso gestiona su propia capa

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            WindowsIntegrationService.ReapplyGlassEffect(hwnd);
            PushToBottom(hwnd);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_SETFOCUS             = 0x0007;
            const int WM_NCHITTEST            = 0x0084;
            const int WM_SIZING               = 0x0214;
            const int WM_MOVING               = 0x0216;
            const int WM_EXITSIZEMOVE         = 0x0232;
            const int WM_NCACTIVATE           = 0x0086;  // fired when window active state changes
            const int WM_DWMCOMPOSITIONCHANGED = 0x031E; // DWM toggled (sleep/wake, theme)
            const int WM_THEMECHANGED         = 0x031A;  // Windows theme changed

            switch (msg)
            {
                // ── Prevent the non-client area repaint that causes white flash ──
                case WM_NCACTIVATE:
                    // Return TRUE to tell Windows we handled painting the nc area ourselves.
                    // Without this, DefWindowProc repaints the nc area and can stomp on
                    // DWM's alpha channel, making the window appear solid momentarily.
                    handled = true;
                    return new IntPtr(1);

                // ── Re-apply DWM extend-frame when compositor resets ──────────
                case WM_DWMCOMPOSITIONCHANGED:
                case WM_THEMECHANGED:
                    WindowsIntegrationService.ReapplyGlassEffect(hwnd);
                    handled = false;
                    break;
                case WM_SETFOCUS:
                    if (!_isMoving)
                    {
                        PushToBottom(hwnd);
                        handled = false;
                    }
                    break;

                case WM_NCHITTEST:
                    if (!_isLocked)
                    {
                        int screenX = unchecked((short)(lParam.ToInt32() & 0xFFFF));
                        int screenY = unchecked((short)((lParam.ToInt32() >> 16) & 0xFFFF));

                        GetWindowRect(hwnd, out RECT wr);
                        double scaleX = Width / (wr.Right - wr.Left);
                        double scaleY = Height / (wr.Bottom - wr.Top);
                        double cx = (screenX - wr.Left) * scaleX;
                        double cy = (screenY - wr.Top) * scaleY;

                        int ht = GetEdgeHit(new Point(cx, cy));
                        if (ht != 0)
                        {
                            handled = true;
                            return new IntPtr(ht);
                        }
                    }
                    break;

                case WM_SIZING:
                    _interaction.Begin(InteractionKind.Resizing);  // estado explícito: el auto-colapso espera
                    _lastOpWasMove = false;                        // redimensionando
                    if (FenceManager.Instance.Settings.EnableGrid)
                        ShowGridOverlay();
                    // Live snap preview during resize — update guides
                    if (FenceManager.Instance.Settings.EnableSnapping)
                    {
                        var liveSnap = FenceManager.Instance.ComputeSnap(Left, Top, Width, Height, this);
                        if (liveSnap.HasAny)
                            SnapGuideOverlay.Instance.Update(liveSnap,
                                new System.Windows.Rect(Left, Top, Width, Height));
                        else
                            SnapGuideOverlay.Instance.HideNow();
                    }
                    break;

                case WM_MOVING:
                {
                    _lastOpWasMove = true;
                    if (FenceManager.Instance.Settings.EnableGrid)
                        ShowGridOverlay();

                    // Panel siempre se mueve LIBRE durante el drag — sin bloqueos.
                    // Solo mostramos guías visuales para indicar dónde va a snapear al soltar.
                    if (FenceManager.Instance.Settings.EnableSnapping &&
                        FenceManager.Instance.Settings.ShowSnapGuides)
                    {
                        var rc2 = System.Runtime.InteropServices.Marshal.PtrToStructure<RECT>(lParam);
                        var src2 = PresentationSource.FromVisual(this);
                        double dpiX2 = src2?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
                        double dpiY2 = src2?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
                        double cL2 = rc2.Left * dpiX2;
                        double cT2 = rc2.Top  * dpiY2;
                        double cW2 = (rc2.Right  - rc2.Left) * dpiX2;
                        double cH2 = (rc2.Bottom - rc2.Top)  * dpiY2;

                        var previewSnap = FenceManager.Instance.ComputeSnap(cL2, cT2, cW2, cH2, this);
                        if (previewSnap.HasAny)
                            SnapGuideOverlay.Instance.Update(previewSnap,
                                new System.Windows.Rect(cL2, cT2, cW2, cH2));
                        else
                            SnapGuideOverlay.Instance.HideNow();
                    }
                    // NUNCA modificar el RECT ni poner handled=true aquí — movimiento 100% libre
                    break;
                }

                case WM_EXITSIZEMOVE:
                    bool endedResize = _interaction.Has(InteractionKind.Resizing);
                    _interaction.End(InteractionKind.Resizing);

                    if (!_isCollapsed && !_isAnimating && Height > TitleBarHeight + 30)
                        _expandedHeight = Height;

                    // Always hide snap guides on mouse-up
                    SnapGuideOverlay.Instance.HideNow();

                    if (_snapApplied)
                    {
                        // Snap ya aplicado por TitleBar_MouseLeftButtonDown (DragMove) — evitar doble snap
                        _snapApplied = false;
                    }
                    else if (_lastOpWasMove)
                    {
                        // MOVER: alineación + screen-edge snap, NUNCA cuadrícula.
                        FenceManager.Instance.SnapToOtherPanels(this);
                    }
                    else
                    {
                        // REDIMENSIONAR: cuadrícula primero (ajusta tamaño a celdas), luego bordes.
                        FenceManager.Instance.SnapToGrid(this);
                        FenceManager.Instance.SnapToOtherPanels(this);
                    }

                    _lastOpWasMove = false;
                    PushToBottom(hwnd);
                    FenceManager.Instance.SaveLayout(force: true);  // force: commit position now

                    // Al terminar de redimensionar con el puntero fuera, el modo AutoRoll vuelve a colapsar
                    // (al mover ya se hacía; al redimensionar el panel se quedaba abierto).
                    if (endedResize && Mode == FenceMode.AutoRoll && !_isPinned && !IsMouseOver && !IsCursorPhysicallyOverWindow())
                        ScheduleAutoRollCollapse();
                    break;
            }
            return IntPtr.Zero;
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            StopAnimation();
            StopRestTimer();
            StopRestWatcher();
            HideIconTip();
            StopFolderPortalWatcher();
            if (_isPanelDeleted) return;
        }

        // ── Movement & Resizing ────────────────────────────────────────────────
        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) return;
            if (_isLocked || e.ClickCount != 1 || e.ButtonState != MouseButtonState.Pressed) return;
            try
            {
                _isMoving = true;
                _autoRollCollapseTimer?.Stop();
                DragMove();
            }
            catch (System.Exception err) { Logger.Debug("DragMove interrumpido (ratón soltado)", err); }
            finally
            {
                _isMoving = false;
                // Hide guides — WM_MOVING has already applied snap live via RECT*
                SnapGuideOverlay.Instance.HideNow();
                // _snapApplied = true prevents WM_EXITSIZEMOVE from double-snapping
                _snapApplied = true;
                // Final commit snap (handles the case where DragMove bypassed WM_MOVING)
                FenceManager.Instance.SnapToOtherPanels(this);
                FenceManager.Instance.SaveLayout(force: true);  // force: position must persist immediately
                PushToBottom(new WindowInteropHelper(this).Handle);

                if (Mode == FenceMode.AutoRoll && !_isPinned && !IsMouseOver && !IsCursorPhysicallyOverWindow())
                {
                    ScheduleAutoRollCollapse();
                }
            }
        }

        private void Window_MouseMove(object sender, MouseEventArgs e)
        {
            _fxOverlay?.Poke();   // modo ahorro: el panel está en uso, la animación no duerme
            (_fxOverlay as FxOverlay)?.OnPointerMove(e);
            var pos = e.GetPosition(this);
            int ht = GetEdgeHit(pos);
            Cursor = ht == 0 ? Cursors.Arrow : GetResizeCursor(ht);
        }

        /// <summary>
        /// Fija, al PULSAR, qué icono (si alguno) es el candidato a arrastre. Cada pulsación lo
        /// reinicia, así que un candidato viejo nunca puede arrastrarse por error.
        /// </summary>
        private void Window_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragCandidate = null;
            _dragSource = null;

            if (e.OriginalSource is not DependencyObject hit) return;

            FenceShortcut? candidate = null;
            bool firstElementSeen = false;

            for (DependencyObject? d = hit; d != null; d = GetParentSafe(d))
            {
                // Pulsar un botón (p. ej. quitar un acceso) nunca inicia un arrastre.
                if (d is System.Windows.Controls.Primitives.ButtonBase) return;

                if (!firstElementSeen && d is FrameworkElement fe)
                {
                    firstElementSeen = true;
                    candidate = fe.DataContext as FenceShortcut;
                }
            }

            if (candidate == null) return;

            _dragCandidate = candidate;
            _dragSource = hit;
            _dragStart = e.GetPosition(this);
        }

        private static DependencyObject? GetParentSafe(DependencyObject d)
            => d is System.Windows.Media.Visual || d is System.Windows.Media.Media3D.Visual3D
                ? System.Windows.Media.VisualTreeHelper.GetParent(d)
                : LogicalTreeHelper.GetParent(d);

        private int GetEdgeHit(Point p)
        {
            if (_isCollapsed)
            {
                bool l = p.X <= ResizeBorder, r = p.X >= Width - ResizeBorder;
                if (l) return HT_LEFT;
                if (r) return HT_RIGHT;
                return 0;
            }

            bool left = p.X <= ResizeBorder, right = p.X >= Width - ResizeBorder;
            bool top = p.Y <= ResizeBorder, bottom = p.Y >= Height - ResizeBorder;
            if (left && top) return HT_TOPLEFT;
            if (right && top) return HT_TOPRIGHT;
            if (left && bottom) return HT_BOTTOMLEFT;
            if (right && bottom) return HT_BOTTOMRIGHT;
            if (left) return HT_LEFT;
            if (right) return HT_RIGHT;
            if (top) return HT_TOP;
            if (bottom) return HT_BOTTOM;
            return 0;
        }

        private static Cursor GetResizeCursor(int ht) => ht switch
        {
            HT_LEFT or HT_RIGHT => Cursors.SizeWE,
            HT_TOP or HT_BOTTOM => Cursors.SizeNS,
            HT_TOPLEFT or HT_BOTTOMRIGHT => Cursors.SizeNWSE,
            _ => Cursors.SizeNESW
        };

        // ── Title editing ──────────────────────────────────────────────────────
        public void BeginRename()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex & ~WS_EX_NOACTIVATE);

            TitleText.Visibility = Visibility.Collapsed;
            TitleEdit.Text = TitleText.Text;
            TitleEdit.Visibility = Visibility.Visible;
            TitleEdit.Focus();
            TitleEdit.SelectAll();
        }

        private void TitleText_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            e.Handled = true;
            BeginRename();
        }

        private void TitleEdit_LostFocus(object sender, RoutedEventArgs e)
        {
            if (!TitleEdit.IsKeyboardFocusWithin)
                CommitTitle();
        }

        private void TitleEdit_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { CommitTitle(); e.Handled = true; }
            if (e.Key == Key.Escape) { CancelTitle(); }
        }

        private void CommitTitle()
        {
            if (!string.IsNullOrWhiteSpace(TitleEdit.Text))
            {
                FenceTitle = TitleEdit.Text.Trim();
                TitleText.Text = FenceTitle;
            }
            TitleEdit.Visibility = Visibility.Collapsed;
            TitleText.Visibility = Visibility.Visible;

            var hwnd = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_NOACTIVATE);
            PushToBottom(hwnd);

            FenceManager.Instance.SaveLayout();
        }

        private void CancelTitle()
        {
            TitleEdit.Visibility = Visibility.Collapsed;
            TitleText.Visibility = Visibility.Visible;

            var hwnd = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_NOACTIVATE);
            PushToBottom(hwnd);
        }

        // ── Buttons ────────────────────────────────────────────────────────────
        private void BtnLock_Click(object sender, RoutedEventArgs e)
        {
            _isLocked = !_isLocked;
            UpdateLockUI();
            FenceManager.Instance.SaveLayout();
        }

        private void UpdateLockUI()
        {
            LockIcon.Content = TitleIconSets.Build(TitleIconRole.Lock, CurrentTitleIconStyle, _isLocked);
            BtnLock.ToolTip = _isLocked ? "Desbloquear movimiento" : "Bloquear movimiento";
        }

        private void BtnPin_Click(object sender, RoutedEventArgs e)
        {
            _isPinned = !_isPinned;
            UpdatePinUI();
            BtnPin.ToolTip = _isPinned ? "Desanclar expandido" : "Anclar expandido";
            _autoRollCollapseTimer?.Stop();

            if (!_isPinned && Mode == FenceMode.AutoRoll)
            {
                if (!IsMouseOver && !IsCursorPhysicallyOverWindow())
                    CollapseContent(animate: true);
            }
            else if (_isPinned && _isCollapsed)
            {
                ExpandContent(animate: true);
            }
            FenceManager.Instance.SaveLayout();
        }

        private void BtnCollapse_Click(object sender, RoutedEventArgs e)
        {
            if (_isCollapsed) ExpandContent(animate: true);
            else CollapseContent(animate: true);
            FenceManager.Instance.SaveLayout();
        }

        private void BtnSettings_Click(object sender, RoutedEventArgs e)
        {
            // La tuerca abre la misma Configuración Global que la bandeja: una sola ventana para toda la app
            // (FenceManager la reutiliza si ya está abierta, aunque se abriera desde otro panel o desde el menú).
            try
            {
                Logger.Info("Tuerca: abriendo Configuración Global...");
                FenceManager.Instance.OpenGlobalSettings();
            }
            catch (Exception ex)
            {
                Logger.Error("Tuerca: fallo al abrir la configuración.", ex);
                MessageBox.Show("No se pudo abrir la configuración:\n" + ex.Message, "KUID");
            }
        }

        /// <summary>Sube la ventana por encima de todo UNA vez y deja de ser «siempre encima»: así otra aplicación puede taparla después.
        /// (Antes la ventana de ajustes quedaba fija delante de todo, incluso con el navegador activo.)</summary>
        private static void BringToFront(Window w)
        {
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Topmost = true;
            w.Activate();
            w.Topmost = false;
        }

        private void BtnDeletePanel_Click(object sender, RoutedEventArgs e)
        {
            if (_isPanelDeleted) return;

            var result = MessageBox.Show(
                $"¿Eliminar el panel '{FenceTitle}'?\n\nPodrás recuperarlo con «Restaurar panel eliminado» en el menú de la bandeja mientras KUID siga abierto.",
                "Eliminar panel",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _isPanelDeleted = true;

                try { FenceManager.Instance.RememberDeleted(GetFenceData()); }
                catch (Exception err) { Logger.Warn("No se pudo guardar el panel eliminado para poder restaurarlo.", err); }

                PanelDeleted?.Invoke(this, this);
                Close();
            }
        }

        // ── Collapse / Expand ──────────────────────────────────────────────────
        public void ApplyMode()
        {
            _autoRollCollapseTimer?.Stop();
            MainBorder.MouseEnter -= AutoRoll_Expand;
            MainBorder.MouseLeave -= AutoRoll_Collapse;

            switch (Mode)
            {
                case FenceMode.Static:
                    _collapseToken = null;
                    ExpandContent(animate: false);
                    break;

                case FenceMode.Collapsed:
                    CollapseContent(animate: false);
                    break;

                case FenceMode.AutoRoll:
                    if (_isPinned)
                    {
                        ExpandContent(animate: false);
                    }
                    else
                    {
                        CollapseContent(animate: false);
                    }
                    MainBorder.MouseEnter += AutoRoll_Expand;
                    MainBorder.MouseLeave += AutoRoll_Collapse;
                    break;
            }
        }

        // ── Liberación de recursos al cerrar ──────────────────────────────────
        /// <summary>
        /// Un DispatcherTimer en marcha mantiene vivo su panel (y consume CPU) aunque la ventana ya
        /// esté cerrada; el FileSystemWatcher de un portal igual. Se detiene todo al cerrar.
        /// </summary>
        protected override void OnClosed(EventArgs e)
        {
            (Application.Current as App)?.FxPanelEffects?.UnregisterFence(FenceId);
            (Application.Current as App)?.FxPanelEffects?.UnregisterBorder(FenceId);
            try { ReleaseResources(); }
            catch (System.Exception err) { Logger.Warn("Error al liberar los recursos de un panel.", err); }

            base.OnClosed(e);
        }

        private void ReleaseResources()
        {
            StopAnimation();

            _autoRollCollapseTimer?.Stop();
            _autoRollCollapseTimer = null;

            _gridOverlayTimer?.Stop();
            _gridOverlayTimer = null;

            StopFolderPortalWatcher();
            HideInsertionLine();
            _interaction.Reset();
        }

        // ── Grid overlay ──────────────────────────────────────────────────────
        private System.Windows.Threading.DispatcherTimer? _gridOverlayTimer;

        private void ShowGridOverlay()
        {
            // Show the overlay window, then auto-hide 600ms after last resize event
            GridOverlayWindow.Instance.ShowForPanel(this);

            // El handler Tick se engancha UNA sola vez. Antes se añadía uno nuevo en cada evento
            // de redimensionado: se acumulaban sin límite y cada Tick los ejecutaba todos.
            if (_gridOverlayTimer == null)
            {
                _gridOverlayTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(600)
                };
                _gridOverlayTimer.Tick += (_, _) =>
                {
                    _gridOverlayTimer?.Stop();
                    GridOverlayWindow.Instance.Hide();
                };
            }

            _gridOverlayTimer.Stop();   // reinicia la cuenta atrás
            _gridOverlayTimer.Start();
        }

        // ── Entrance animation ────────────────────────────────────────────────
        private void PlayEntranceAnimation()
        {
            // Solo fundido de entrada. Usa FillBehavior.Stop y devuelve el control de
            // Opacity al terminar: si la animación "retiene" el valor (HoldEnd), la
            // opacidad deja de responder al deslizador de configuración y a Peek.
            double targetOpacity = Opacity > 0 ? Opacity : 1.0;
            if (_opacityBeforePeek > 0) targetOpacity = _opacityBeforePeek;

            var fade = new DoubleAnimation(0, targetOpacity,
                new Duration(TimeSpan.FromMilliseconds(300)))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior   = FillBehavior.Stop
            };
            fade.Completed += (_, _) =>
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = targetOpacity;
            };
            BeginAnimation(OpacityProperty, fade);
        }


        // ── System theme ──────────────────────────────────────────────────────
        /// <summary>Called by FenceManager when Windows switches dark/light mode.</summary>
        public void ApplySystemTheme(bool isDark)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            WindowsIntegrationService.ApplyDarkTitleBar(hwnd, isDark);

            // Adjust panel background alpha for better contrast on each mode
            if (MainBorder.Background is SolidColorBrush bg)
            {
                var c = bg.Color;
                c.A = (byte)(isDark ? Math.Min(255, c.A + 20) : Math.Max(180, c.A - 10));
                MainBorder.Background = new SolidColorBrush(c);
            }
        }

        // ── Icon size ──────────────────────────────────────────────────────────

        // FIX 5 & 6: ApplyIconSize now updates the WrapPanel's ItemWidth/ItemHeight
        // and the icon/container sizes dynamically via the Tag property binding,
        // which the XAML DataTemplate reads to scale correctly.
        public void ApplyIconSize()
        {
            int px = (int)IconSize;           // 32, 48, 64
            int container = px + 4;           // IconContainer border size (36, 52, 68)
            int imgSize   = (int)(px * 0.85); // Image inside container (27, 41, 54)
            int cell      = container + 20;   // WrapPanel cell width  (56, 72, 88)

            // Tag = "cellSize|containerSize|imageSize"  — read by RefreshUI
            if (ContentItems != null)
                ContentItems.Tag = $"{cell}|{container}|{imgSize}";

            RefreshUI();
        }

        // ── UI Refresh ─────────────────────────────────────────────────────────
        public void RefreshUI()
        {
            // Parse sizes from Tag (set by ApplyIconSize)
            int cell = 80, container = 52, img = 40;
            if (ContentItems?.Tag is string tag)
            {
                var parts = tag.Split('|');
                if (parts.Length == 3)
                {
                    int.TryParse(parts[0], out cell);
                    int.TryParse(parts[1], out container);
                    int.TryParse(parts[2], out img);
                }
            }

            // Update WrapPanel dimensions
            var wrapPanel = ContentItems != null ? FindVisualChild<AlignedWrapPanel>(ContentItems, null) : null;
            if (wrapPanel != null)
            {
                wrapPanel.ItemWidth  = cell;
                wrapPanel.ItemHeight = cell + LabelExtra;
            }

            // ObservableCollection notifica al ItemsControl automáticamente.
            // Solo asignamos ItemsSource la primera vez.
            if (ContentItems != null && !ReferenceEquals(ContentItems.ItemsSource, Shortcuts))
                ContentItems.ItemsSource = Shortcuts;

            // DropHint: visible solo cuando no hay shortcuts
            if (DropHint != null)
                DropHint.Visibility = Shortcuts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            // Aplicar tamaños de ícono DESPUÉS del layout pass de WPF
            int capturedContainer = container;
            int capturedImg       = img;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                new Action(() =>
                {
                    ApplyIconSizeToItems(capturedContainer, capturedImg);
                    // Actualizar DropHint de nuevo por si cambió durante el layout
                    if (DropHint != null)
                        DropHint.Visibility = Shortcuts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }));
        }

        // Apply icon sizes to all rendered shortcut item containers
        private void ApplyIconSizeToItems(int containerSize, int imageSize)
        {
            // Also update WrapPanel here in case it wasn't ready during RefreshUI
            var wrapPanel = ContentItems != null ? FindVisualChild<AlignedWrapPanel>(ContentItems, null) : null;
            if (wrapPanel != null)
            {
                int cell = containerSize + 20;
                wrapPanel.ItemWidth  = cell;
                wrapPanel.ItemHeight = cell + LabelExtra;
            }

            if (ContentItems?.ItemContainerGenerator == null) return;
            for (int i = 0; i < ContentItems.Items.Count; i++)
            {
                var item = ContentItems.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement;
                if (item == null) continue;

                var iconContainer = FindVisualChild<Border>(item, "IconContainer");
                if (iconContainer != null)
                {
                    iconContainer.Width        = containerSize;
                    iconContainer.Height       = containerSize;
                    iconContainer.CornerRadius = new CornerRadius(containerSize / 4.5);

                    // Sin nombres bajo los iconos no hay etiqueta que ocupe el hueco de abajo: el icono se centra en su
                    // celda (antes quedaba ~2 px arriba y ~18 px abajo dentro de la caja de hover). La X de borrar y la
                    // onda de apertura siguen estos valores por enlace / copia.
                    bool hiddenLabels = LabelMode == "Hidden";
                    iconContainer.VerticalAlignment = hiddenLabels ? VerticalAlignment.Center : VerticalAlignment.Top;
                    // Con nombres: 5 px arriba, 2 px de separación con el nombre (que va en la fila de debajo).
                    iconContainer.Margin            = hiddenLabels ? new Thickness(0) : new Thickness(0, 5, 0, 2);
                }

                var image = FindVisualChild<Image>(item, null);
                if (image != null)
                {
                    image.Width   = imageSize;
                    image.Height  = imageSize;
                    image.Stretch = System.Windows.Media.Stretch.Uniform;
                }

                // The named ShortcutGrid — find it by name, not just first Grid
                var grid = FindVisualChild<Grid>(item, "ShortcutGrid");
                if (grid != null)
                {
                    int cell = containerSize + 20;
                    grid.Width  = cell;
                    // Sin nombres: celda fija con el icono centrado. Con nombres: alto automático, la caja de hover
                    // envuelve icono + nombre (1 o 2 líneas) y cabe en el hueco de fila (cell + LabelExtra).
                    grid.Height = LabelMode == "Hidden" ? cell : double.NaN;

                    // El nombre se ajusta al ancho REAL de la celda (antes era fijo, 66 px): con iconos pequeños
                    // (celda de 56 px) el texto sobresalía y se cortaba en los bordes.
                    var label = FindVisualChild<TextBlock>(item, "NameLabel");
                    if (label != null)
                    {
                        label.Width = Math.Max(24, cell - 6);
                        label.FontFamily = FontChoices.Resolve(LabelFont, "Segoe UI");   // tipo de letra elegido para los nombres
                    }
                }
            }
        }

        // ── Data serialization ─────────────────────────────────────────────────
        public FenceData GetFenceData()
        {
            // Read position directly from HWND to get the real physical position,
            // then convert back to logical units. This avoids stale WPF Left/Top
            // values that can lag behind after SetWindowPos calls in ApplySnap.
            double logLeft = Left, logTop = Top;
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    GetWindowRect(hwnd, out var rc);
                    var ps = System.Windows.PresentationSource.FromVisual(this);
                    double sx = ps?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
                    double sy = ps?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
                    logLeft = rc.Left  * sx;
                    logTop  = rc.Top   * sy;
                }
            }
            catch (System.Exception err) { Logger.Debug("Se usa Left/Top de WPF como posición alternativa", err); }

            return new FenceData
            {
                Title = FenceTitle,
                X = logLeft,
                Y = logTop,
                Width = Width,
                // FIX 3: Save _expandedHeight so it is restored on next load
                Height = _isCollapsed ? _expandedHeight : Height,
                IsCollapsed = _isCollapsed,
                Opacity = Opacity,
                BackgroundColor = BrushToHex(MainBorder.Background),
                BorderColor = BrushToHex(MainBorder.BorderBrush),
                TitleColor = BrushToHex(TitleBar.Background),
                Mode = Mode,
                IconSize = IconSize,
                IsLocked = _isLocked,
                IsPinned = _isPinned,
                FrameStyle = _frameStyle,
                FrameColor = _frameColor,
                ShowTitle = ShowTitle,
                Id = FenceId,
                FxRecipeId = FxRecipeId,
                FxConfiguration = FxConfiguration.Copy(),
                BorderFx = BorderFx.Copy(),
                IconAlign = IconAlign,
                IconVAlign = IconVAlign,
                LabelMode = LabelMode,
                BorderWidth = PanelBorderWidth,
                CornerRadius = PanelCornerRadius,
                TitleAlign = TitleAlign,
                TitleFontSize = TitleFontSize,
                TitleWeight = TitleWeight,
                TitleFont = TitleFont,
                LabelFont = LabelFont,
                TitleTextColor = TitleTextColor,
                ShowAccentBar = ShowAccentBar,
                ShowScrollBar = ShowScrollBar,
                SkinFile = SkinFile,
                SkinMode = SkinMode,
                SkinSlice = SkinSlice,
                SkinOpacity = SkinOpacity,
                SkinInFront = SkinInFront,
                SkinZoom = SkinZoom,
                SkinOffsetX = SkinOffsetX,
                SkinOffsetY = SkinOffsetY,
                SkinInset = SkinInset,
                SkinFlipH = SkinFlipH,
                AnimationTheme = AnimationTheme,
                AnimationColor = AnimationColor,
                AnimationSpeed = AnimationSpeed,
                AnimationDensity = AnimationDensity,
                AnimationBrightness = AnimationBrightness,
                AnimationLayerColors = AnimationLayerColors,
                AnimationSize = AnimationSize,
                AnimationWind = AnimationWind,
                IsFolderPortal = IsFolderPortal,
                FolderPortalPath = FolderPortalPath,
                Shortcuts = Shortcuts
                    .Select(s => new ShortcutData { Name = s.Name, Path = s.Path, BackupPath = string.IsNullOrEmpty(s.BackupPath) ? null : s.BackupPath, FileId = string.IsNullOrEmpty(s.FileId) ? null : s.FileId })
                    .ToList(),
                Placement = PlacementService.Instance.AnchorForSave(this)
            };
        }

        private static string BrushToHex(Brush? brush)
        {
            if (brush is SolidColorBrush scb)
            {
                var c = scb.Color;
                return $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
            }
            return "#D20A0A18";
        }

        // ── Helpers ────────────────────────────────────────────────────────────
        /// <summary>
        /// Aplica un color guardado. <paramref name="minAlpha"/> es un SUELO de opacidad (no un valor
        /// impuesto): solo sube alfas tan bajos que el panel dejaría de recibir clics.
        /// </summary>
        private static void TrySetBrush(Action<Brush> apply, string hex, string fallback,
            byte? minAlpha = null)
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(hex)!;
                if (minAlpha.HasValue && color.A < minAlpha.Value) color.A = minAlpha.Value;
                apply(new SolidColorBrush(color));
            }
            catch (System.Exception err)
            {
                Logger.Debug("Color guardado ilegible; se usa el de fábrica.", err);
                apply(new SolidColorBrush((Color)ColorConverter.ConvertFromString(fallback)!));
            }
        }

        private static T? FindVisualChild<T>(DependencyObject parent, string? name) where T : FrameworkElement
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T fe && (name == null || fe.Name == name)) return fe;
                var found = FindVisualChild<T>(child, name);
                if (found != null) return found;
            }
            return null;
        }

    }
}
