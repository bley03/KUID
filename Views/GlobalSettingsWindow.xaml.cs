using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Collections.Generic;

namespace KUID.Views
{
    public partial class GlobalSettingsWindow : Window
    {
        private readonly AppSettings _s;
        private bool _loading = true;

        private class PreviewPanelModel
        {
            public string Title { get; set; } = "";
            public Border OuterBorder { get; set; } = null!;
            public Border BackgroundBorder { get; set; } = null!;
            public Border TitleBarBorder { get; set; } = null!;
            public Rectangle AccentBar { get; set; } = null!;
            public TextBlock TitleText { get; set; } = null!;
            public FrameworkElement BtnLock { get; set; } = null!;
            public FrameworkElement BtnPin { get; set; } = null!;
            public FrameworkElement BtnCollapse { get; set; } = null!;
            public FrameworkElement BtnSettings { get; set; } = null!;
            public FrameworkElement BtnDelete { get; set; } = null!;
            public Grid FxHost { get; set; } = null!;
            public ParticleOverlay? FxOverlay { get; set; }
            public ParticleKind? CurrentKind { get; set; }
            public KUID.Views.FxOverlay? RecipeOverlay { get; set; }   // calificado: este tipo ya tiene una propiedad llamada FxOverlay
            public string? CurrentRecipeId { get; set; }
            public List<Image> ShortcutImages { get; set; } = new();
        }

        private readonly List<PreviewPanelModel> _previewPanels = new();

        public GlobalSettingsWindow()
        {
            InitializeComponent();
            // Mods apagado por ahora: sin página en el menú. La tienda es independiente (StoreState).
            NavMods.Visibility = ModsFeature.Enabled ? Visibility.Visible : Visibility.Collapsed;
            StoreState.Default.Changed += OnStoreStateChanged;
            Closed += (_, _) => StoreState.Default.Changed -= OnStoreStateChanged;
            _s = FenceManager.Instance.Settings;
            LoadSettings();
            LoadPerformanceSettings();
            RefreshHomeQuick();
            LoadAnimationSettings();
            LoadBorderAnimSettings();
            TbStoragePath.Text = StorageService.StorageInfo;
            InitializeLivePreview();
            UpdateAnimColorSwatch();
            UpdateAuroraLayerButtons();
            UpdatePreviews();
            InitializeSearch();
            LoadLookControls();
            LoadSkinControls();
            WireLegacyHandlers();
            _loading = false;
            InitializeViewMode();
        }

        // ── Draggable chrome ───────────────────────────────────────────────────
        private void TitleBar_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
                DragMove();
        }

        // ── Sidebar navigation ────────────────────────────────────────────────
        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            // Los eventos Checked se disparan durante InitializeComponent, antes de que existan todas las páginas.
            if (PageHome == null || PageMods == null) return;

            foreach (var (nav, page) in NavPages())
                page.Visibility = ReferenceEquals(sender, nav) ? Visibility.Visible : Visibility.Collapsed;

            if      (sender == NavHome)        RefreshHomeQuick();
            else if (sender == NavAppearance)  MoveLivePreview(PageAppearance, 2);
            else if (sender == NavEffects)     MoveLivePreview(PageEffects, 3);
            else if (sender == NavPerformance) UpdatePerfStatus();
            else if (sender == NavMods)        RefreshModsList();
        }

        /// <summary>Cada botón de la barra lateral con su página, en el orden del menú.</summary>
        private (RadioButton Nav, UIElement Page)[] NavPages() => new (RadioButton, UIElement)[]
        {
            (NavHome,        PageHome),
            (NavAppearance,  PageAppearance),
            (NavEffects,     PageEffects),
            (NavIcons,       PageIcons),
            (NavFrame,       PageFrame),
            (NavBehavior,    PageBehavior),
            (NavPeek,        PagePeek),
            (NavOrganize,    PageOrganize),
            (NavSystem,      PageSystem),
            (NavPerformance, PagePerformance),
            (NavStorage,     PageStorage),
            (NavMods,        PageMods),
        };

        /// <summary>Las tarjetas de Inicio llevan en Tag el nombre del botón de la barra lateral al que saltan.</summary>
        private void HomeCard_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string name && FindName(name) is RadioButton nav)
                nav.IsChecked = true;
        }

        // ── Load ───────────────────────────────────────────────────────────────
        private void LoadSettings()
        {
            CbStartWithWindows.IsChecked   = _s.StartWithWindows;
            CbShowSplash.IsChecked         = _s.ShowSplash;
            CbAutoSave.IsChecked           = _s.AutoSave;
            CbPeekEnabled.IsChecked        = _s.PeekEnabled;
            CbEnergySaver.IsChecked        = _s.AnimationIdleSleep;
            TbPeekHotkey.Text              = PeekHotkey.ResolveOrDefault(_s.PeekHotkey).Display();
            CbPeekToggle.IsChecked         = _s.PeekToggle;
            CbFpsCap.SelectedIndex         = _s.AnimationFpsCap == 30 ? 1 : 0;
            SelectByTag(CbRestMode,       RestModes.Norm(_s.RestMode));
            SliderGhost.Value              = RestModes.ClampGhost(_s.GhostRestOpacity) * 100.0;
            TbGhost.Text                   = SliderGhost.Value < 1 ? "Invisible" : $"{SliderGhost.Value:0} %";
            SliderGhostDelay.Value         = RestModes.ClampRestDelay(_s.GhostDelaySeconds);
            TbGhostDelay.Text              = RestModes.DelayText(SliderGhostDelay.Value);
            SelectByTag(CbIconHoverAnim,  IconAnimationModes.NormHover(_s.IconHoverAnim));
            SelectByTag(CbIconLaunchAnim, IconAnimationModes.NormLaunch(_s.IconLaunchAnim));
            SelectByTag(CbIconTooltip,    IconTooltipModes.Resolve(_s.IconTooltipMode, _s.ShowPathTooltip));
            CbAutoHideTitleButtons.IsChecked = _s.AutoHideTitleButtons;
            CbPushPanels.IsChecked = _s.PushPanelsOnExpand;
            SelectByTag(CbTitleIconStyle, TitleIconSets.Norm(_s.TitleIconStyle));
            RefreshTitleIconPreview();
            SelectByTag(CbPanelFrame, FrameKinds.All[(int)FrameKinds.Parse(_s.PanelFrameStyle)]);
            CbFrameFollowBorder.IsChecked = _s.PanelFrameFollowBorder;
            RefreshFrameColorSwatch();
            CbEnableSnapping.IsChecked     = _s.EnableSnapping;
            CbSnapScreenEdges.IsChecked    = _s.SnapToScreenEdges;
            CbSnapScreenCenter.IsChecked   = _s.SnapToScreenCenter;
            CbShowSnapGuides.IsChecked     = _s.ShowSnapGuides;
            CbEnableGrid.IsChecked         = _s.EnableGrid;
            CbEnableAutoOrganize.IsChecked = _s.EnableAutoOrganize;
            var rShortcuts = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Programas");
            CbRuleShortcuts.IsChecked = rShortcuts?.Enabled ?? true;
            var rImg = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Imágenes");
            CbRuleImages.IsChecked = rImg?.Enabled ?? true;
            var rDoc = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Documentos");
            CbRuleDocs.IsChecked = rDoc?.Enabled ?? true;
            var rInst = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Instaladores");
            CbRuleInstallers.IsChecked = rInst?.Enabled ?? true;
            var rComp = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Comprimidos");
            CbRuleCompressed.IsChecked = rComp?.Enabled ?? true;
            TbGridCols.Text                = _s.GridColumns.ToString();
            TbGridRows.Text                = _s.GridRows.ToString();
            TbAutoSaveInterval.Text        = _s.AutoSaveInterval.ToString();
            SliderSnap.Value               = _s.SnapTolerance;
            TbSnap.Text                    = $"{_s.SnapTolerance:0} px";

            // Title bar button visibility
            CbShowLockBtn.IsChecked     = _s.ShowLockButton;
            CbShowPinBtn.IsChecked      = _s.ShowPinButton;
            CbShowCollapseBtn.IsChecked = _s.ShowCollapseButton;
            CbShowSettingsBtn.IsChecked = _s.ShowSettingsButton;
            CbShowDeleteBtn.IsChecked   = _s.ShowDeleteButton;

            // Live preview toggle
            CbLivePreview.IsChecked = _s.LiveColorPreview;

            // Los paneles nuevos copian el estilo de los existentes
            CbInheritStyle.IsChecked = _s.InheritStyleForNewFences;

            // Opacity from DefaultBackground alpha channel
            try
            {
                var c = ColorConverter.ConvertFromString(_s.DefaultBackground) is Color col2 ? col2 : Colors.Transparent;
                double opacity = c.A / 255.0;
                SliderOpacity.Value = Math.Round(opacity * 20) / 20;
                TbOpacity.Text = $"{opacity * 100:0}%";
            }
            catch (System.Exception err) { Logger.Debug("Color de fondo por defecto ilegible; se usa 92%", err); SliderOpacity.Value = 0.92; TbOpacity.Text = "92%"; }

            TbBgColor.Text     = _s.DefaultBackground;
            TbBorderColor.Text = _s.GlobalBorderColor;
            TbTitleColor.Text  = _s.GlobalTitleColor;
            InitColorPalettes();
            UpdatePreviews();

            CbDefaultMode.SelectedIndex = _s.DefaultMode switch
            {
                FenceMode.Static    => 0,
                FenceMode.AutoRoll  => 1,
                FenceMode.Collapsed => 2,
                _                   => 1
            };

            CbDefaultIconSize.SelectedIndex = _s.DefaultIconSize switch
            {
                IconSize.Small => 0,
                IconSize.Large => 2,
                _              => 1
            };
        }

        // ── Helpers ───────────────────────────────────────────────────────────
        private void UpdatePreviews()
        {
            UpdateCardSelection();
            RefreshColorFieldStates();
            RefreshFrameColorSwatch();
            if (BgPreview == null) return;
            SolidColorBrush? bg = TryParseBrush(TbBgColor.Text,     out var bgB) ? bgB : null;
            SolidColorBrush? br = TryParseBrush(TbBorderColor.Text, out var brB) ? brB : null;
            SolidColorBrush? ti = TryParseBrush(TbTitleColor.Text,  out var tiB) ? tiB : null;

            if (bg != null) BgPreview.Background     = bg;
            if (br != null) BorderPreview.Background = br;
            if (ti != null) TitlePreview.Background  = ti;

            if (BadgeActiveProfile != null)
            {
                string animName = (CbAnimTheme?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Personalizado";
                if (animName.Contains("  ")) animName = animName.Substring(animName.IndexOf("  ") + 2).Trim();
                BadgeActiveProfile.Text = animName;
            }

            string animTheme = (CbAnimTheme?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "none";
            bool hasParticles = AnimationThemes.TryGetKind(animTheme, out var kind);
            double speed = AnimationThemes.ClampSpeed(SliderAnimSpeed?.Value ?? 1.0);
            double density = AnimationThemes.ClampDensity(SliderAnimDensity?.Value ?? 1.0);
            Color animColor = Colors.White;
            if (!string.IsNullOrWhiteSpace(TbAnimColor?.Text) && TryParseColor(TbAnimColor.Text, out var parsedColor))
                animColor = parsedColor;
            else if (br != null)
                animColor = br.Color;

            double iconDimension = _s.DefaultIconSize switch
            {
                IconSize.Small => 28,
                IconSize.Large => 46,
                _ => 36
            };

            // Efecto del motor de recetas (fxr-*): se resuelve una sola vez y cada panel de muestra crea su propia capa.
            FxRecipe? previewRecipe = null;
            if (PerformanceState.Current.AmbientFx && FxLibrary.IsRecipeTheme(animTheme)
                && FxLibrary.TryResolve(animTheme, ModsFolder, out FxRecipe resolvedRecipe))
                previewRecipe = resolvedRecipe;
            string previewOverride = AnimationThemes.NormalizeColorList(TbAuroraColors?.Text);
            if (previewOverride.Length == 0) previewOverride = AnimationThemes.NormalizeColor(TbAnimColor?.Text);

            foreach (var p in _previewPanels)
            {
                if (bg != null) p.BackgroundBorder.Background = bg;
                if (br != null)
                {
                    p.OuterBorder.BorderBrush = br;
                    p.AccentBar.Fill = br;
                }
                if (ti != null) p.TitleBarBorder.Background = ti;

                p.BtnLock.Visibility     = _s.ShowLockButton ? Visibility.Visible : Visibility.Collapsed;
                p.BtnPin.Visibility      = _s.ShowPinButton ? Visibility.Visible : Visibility.Collapsed;
                p.BtnCollapse.Visibility = _s.ShowCollapseButton ? Visibility.Visible : Visibility.Collapsed;
                p.BtnSettings.Visibility = _s.ShowSettingsButton ? Visibility.Visible : Visibility.Collapsed;
                p.BtnDelete.Visibility   = _s.ShowDeleteButton ? Visibility.Visible : Visibility.Collapsed;

                foreach (var img in p.ShortcutImages)
                {
                    img.Width = iconDimension;
                    img.Height = iconDimension;
                }

                if (previewRecipe != null)
                {
                    if (p.FxOverlay != null)
                    {
                        p.FxHost.Children.Clear();
                        p.FxOverlay = null;
                        p.CurrentKind = null;
                    }
                    if (p.RecipeOverlay == null || p.CurrentRecipeId != animTheme)
                    {
                        p.RecipeOverlay?.Stop();
                        p.FxHost.Children.Clear();
                        p.RecipeOverlay = new FxOverlay(previewRecipe) { IsHitTestVisible = false };
                        p.CurrentRecipeId = animTheme;
                        p.FxHost.Children.Add(p.RecipeOverlay);
                    }
                    p.RecipeOverlay.Configure(previewOverride, speed, density);
                    continue;
                }
                if (p.RecipeOverlay != null)
                {
                    p.RecipeOverlay.Stop();
                    p.FxHost.Children.Clear();
                    p.RecipeOverlay = null;
                    p.CurrentRecipeId = null;
                }

                if (hasParticles && PerformanceState.Current.AmbientFx)
                {
                    if (p.FxOverlay == null || p.CurrentKind != kind)
                    {
                        p.FxHost.Children.Clear();
                        p.FxOverlay = new ParticleOverlay(kind) { IsHitTestVisible = false };
                        p.CurrentKind = kind;
                        p.FxHost.Children.Add(p.FxOverlay);
                    }
                    p.FxOverlay.Configure(animColor, speed, density);
                }
                else
                {
                    if (p.FxOverlay != null)
                    {
                        p.FxHost.Children.Clear();
                        p.FxOverlay = null;
                        p.CurrentKind = null;
                    }
                }
            }
        }

        
        // ── Helpers ───────────────────────────────────────────────────────────
        private static bool TryParseBrush(string hex, out SolidColorBrush brush)
        {
            try { var c = (Color)ColorConverter.ConvertFromString(hex)!; brush = new SolidColorBrush(c); return true; }
            catch (System.Exception err) { Logger.Debug("Color no válido", err); brush = new SolidColorBrush(Colors.Gray); return false; }
        }

        private static bool TryParseColor(string hex, out Color color)
        {
            try { color = (Color)ColorConverter.ConvertFromString(hex)!; return true; }
            catch (System.Exception err) { Logger.Debug("Color no válido", err); color = Colors.Gray; return false; }
        }

        private static string ColorToHex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

        // ── Mods page ─────────────────────────────────────────────────────────
        private static string ModsFolder =>
            System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(
                    System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName)!,
                "Mods");

        private void RefreshModsList()
        {
            TbModsPath.Text = ModsFolder;
            System.IO.Directory.CreateDirectory(ModsFolder);

            var files = System.IO.Directory.GetFiles(ModsFolder, "*.kuid");
            var items = files.Select(f => new ModItem
            {
                Name = System.IO.Path.GetFileNameWithoutExtension(f),
                Path = f
            }).ToList();

            ModsList.ItemsSource = items;
            TbNoMods.Visibility  = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnOpenModsFolder_Click(object sender, RoutedEventArgs e)
        {
            System.IO.Directory.CreateDirectory(ModsFolder);
            System.Diagnostics.Process.Start("explorer.exe", ModsFolder);
        }

        private void BtnReloadMods_Click(object sender, RoutedEventArgs e) => RefreshModsList();

        /// <summary>La tienda se crea la primera vez que se abre la página (no gasta nada mientras nadie la usa).</summary>
        private void EnsureStorePanel()
        {
            if (StoreHost.Content != null) return;
            // Instalar o quitar actualiza Temas por sí solo (StoreState.Changed → OnStoreStateChanged).
            StoreHost.Content = new StorePanel();
        }

        /// <summary>Atajo hacia la tienda: abre Efectos en la pestaña Tienda.</summary>
        private void BtnOpenStore_Click(object sender, RoutedEventArgs e)
        {
            NavEffects.IsChecked = true;
            RbEffTabStore.IsChecked = true;
        }

        /// <summary>Pestañas de Efectos: «Mis efectos» (biblioteca y ajustes) y «Tienda de efectos».</summary>
        private void EffectsTab_Checked(object sender, RoutedEventArgs e)
        {
            // Checked se dispara durante InitializeComponent, antes de que existan los paneles.
            if (EffectsLibraryPanel == null || EffectsStorePanel == null || RbEffTabStore == null) return;
            bool store = RbEffTabStore.IsChecked == true;
            EffectsLibraryPanel.Visibility = store ? Visibility.Collapsed : Visibility.Visible;
            EffectsStorePanel.Visibility   = store ? Visibility.Visible   : Visibility.Collapsed;
            if (LivePreviewCard != null && LivePreviewCard.Parent == PageEffects)
                LivePreviewCard.Visibility = store ? Visibility.Collapsed : Visibility.Visible;
            if (store) EnsureStorePanel();
        }

        private void BtnCreateSampleMod_Click(object sender, RoutedEventArgs e)
        {
            System.IO.Directory.CreateDirectory(ModsFolder);
            string samplePath = System.IO.Path.Combine(ModsFolder, "mi_animacion.kuid");
            if (!System.IO.File.Exists(samplePath))
            {
                System.IO.File.WriteAllText(samplePath, @"{
  ""GlowColor"":    ""#00D4FF"",
  ""BlurMin"":      8,
  ""BlurMax"":      28,
  ""OpacityMin"":   0.4,
  ""OpacityMax"":   0.9,
  ""OpacitySpeed"": 0.7,
  ""Speed"":        0.08,
  ""FrameMs"":      50
}");
            }
            // Ejemplo de mod de partículas (Type: rain | snow | embers | starfield | aurora)
            string fxSamplePath = System.IO.Path.Combine(ModsFolder, "mi_lluvia_neon.kuid");
            if (!System.IO.File.Exists(fxSamplePath))
            {
                System.IO.File.WriteAllText(fxSamplePath, @"{
  ""Type"":            ""rain"",
  ""Color"":           ""#00D4FF"",
  ""ParticleSpeed"":   1.2,
  ""ParticleDensity"": 1.0
}");
            }

            System.Diagnostics.Process.Start("notepad.exe", samplePath);
            RefreshModsList();
        }

        private class ModItem
        {
            public string Name { get; set; } = "";
            public string Path { get; set; } = "";
        }
    }
}
