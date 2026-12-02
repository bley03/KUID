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
    public partial class GlobalSettingsWindow
    {
        // ── Animaciones de los paneles (Fase 5D) ────────────────────────────────
        // Los temas animados se aplican a TODOS los fences (igual que los temas de color); se guardan con cada panel.

        private void LoadAnimationSettings()
        {
            // Efectos disponibles: los básicos y los de la tienda que el usuario tenga instalados.
            AddDynamicThemeItems();
            RebuildStoreEffectTiles();

            // Valores actuales: los del primer panel (normalmente todos comparten animación).
            FencePanel? first = FenceManager.Instance.Fences.FirstOrDefault();
            // Se usa el tema que el panel guardó (p. ej. «fx-aurora»), que es el que existe en las tarjetas y en el combo.
            // La receta migrada («fxr-aurora_rosa») solo sirve si el panel no tiene tema y la receta está activa.
            string theme = first?.AnimationTheme ?? "none";
            if (string.IsNullOrWhiteSpace(theme) || string.Equals(theme, "none", StringComparison.OrdinalIgnoreCase))
                theme = first?.FxConfiguration is { Enabled: true, RecipeId.Length: > 0 } active
                    ? FxLibrary.ThemeIdFor(active.RecipeId)
                    : "none";
            SelectAnimTheme(theme);
            TbAnimColor.Text        = first?.AnimationColor ?? string.Empty;
            SliderAnimSpeed.Value   = AnimationThemes.ClampSpeed(first?.AnimationSpeed ?? 1.0);
            SliderAnimDensity.Value = AnimationThemes.ClampDensity(first?.AnimationDensity ?? 1.0);
            TbAnimSpeed.Text        = $"{SliderAnimSpeed.Value:0.0}×";
            TbAnimDensity.Text      = $"{SliderAnimDensity.Value:0.0}×";
            SliderAnimBrightness.Value = AnimationThemes.ClampBrightness(first?.AnimationBrightness ?? 1.0);
            SliderAnimSize.Value       = AnimationThemes.ClampSize(first?.AnimationSize ?? 1.0);
            SliderAnimWind.Value       = AnimationThemes.ClampWind(first?.AnimationWind ?? 0.0);
            TbAuroraColors.Text        = first?.AnimationLayerColors ?? string.Empty;
            TbAnimBrightness.Text   = $"{SliderAnimBrightness.Value * 100:0}%";
            TbAnimSize.Text         = $"{SliderAnimSize.Value:0.0}×";
            TbAnimWind.Text         = $"{(int)Math.Round(SliderAnimWind.Value * 100):+0;-0;0}%";
            UpdateAnimPauseNote();
            UpdateAnimColorSwatch();
            UpdateAuroraLayerButtons();
        }

        /// <summary>Añade a la lista de temas un «📦 nombre» por cada .kuid de la carpeta Mods.</summary>
        private void AddModThemeItems()
        {
            try
            {
                string modsDir = FencePanel.ModsFolderPath;
                if (System.IO.Directory.Exists(modsDir))
                    foreach (string file in System.IO.Directory.GetFiles(modsDir, "*.kuid"))
                    {
                        string modName = System.IO.Path.GetFileNameWithoutExtension(file);
                        AddThemeItem(modName, "📦  " + modName);
                    }

                // Efectos propios con capas (*.kuidfx): se usan como tema «fxr-<nombre>». Si repiten el nombre de uno incluido, lo sustituyen.
                foreach (var ue in FxLibrary.ListUserEffects(modsDir))
                {
                    if (FxLibrary.TryGetBuiltin(ue.Id, out _)) continue;
                    AddThemeItem(FxLibrary.ThemeIdFor(ue.Id), "📦  " + ue.Name);
                }
            }
            catch (Exception ex) { Logger.Warn("No se pudo listar los mods de animación.", ex); }
        }

        // Elementos del selector que se pueden reconstruir (efectos disponibles y mods); los fijos del XAML no se tocan.
        private readonly List<System.Windows.Controls.ComboBoxItem> _dynamicThemeItems = new();

        private void AddThemeItem(string tag, string content)
        {
            var item = new System.Windows.Controls.ComboBoxItem { Tag = tag, Content = content };
            CbAnimTheme.Items.Add(item);
            _dynamicThemeItems.Add(item);
        }

        /// <summary>Añade al selector los efectos que el usuario puede elegir (básicos + tienda instalada) y, si están activos, los mods.</summary>
        private void AddDynamicThemeItems()
        {
            foreach (var fx in FxLibrary.AvailableEntries())
                AddThemeItem(FxLibrary.ThemeIdFor(fx.Id), fx.Emoji + "  " + fx.Name);

            if (ModsFeature.Enabled) AddModThemeItems();
        }

        /// <summary>La tienda instaló o quitó algo: Temas se actualiza al instante, sin reabrir la ventana.</summary>
        private void OnStoreStateChanged()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(RefreshThemeItems)); return; }
            RefreshThemeItems();
        }

        /// <summary>Reconstruye el selector y las tarjetas de «Efectos de la tienda» sin cambiar el tema elegido ni reiniciar animaciones.</summary>
        private void RefreshThemeItems()
        {
            bool was = _loading;
            _loading = true;   // reconstruir la lista no debe disparar «aplicar a todos»
            try
            {
                string current = (CbAnimTheme.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "none";
                foreach (var item in _dynamicThemeItems) CbAnimTheme.Items.Remove(item);
                _dynamicThemeItems.Clear();
                AddDynamicThemeItems();
                RebuildStoreEffectTiles();
                SelectAnimTheme(current);
            }
            catch (Exception ex) { Logger.Warn("No se pudo refrescar la lista de temas.", ex); }
            finally { _loading = was; }

            ResetPanelsUsingUnavailableEffects();
        }

        /// <summary>Si se desinstaló un efecto que algún panel estaba usando, ese panel vuelve a «sin animación».</summary>
        private void ResetPanelsUsingUnavailableEffects()
        {
            bool changed = false;
            foreach (FencePanel fence in FenceManager.Instance.Fences.ToList())
            {
                try
                {
                    if (StoreCatalog.IsThemeAvailable(fence.AnimationTheme)) continue;
                    fence.ApplyAnimation("none", synchronizeFxConfiguration: true);
                    changed = true;
                }
                catch (Exception ex) { Logger.Warn("No se pudo quitar un efecto desinstalado de un panel.", ex); }
            }
            if (changed)
            {
                FenceManager.Instance.SaveLayout();
                UpdatePreviews();
            }
            UpdateAuroraLayerButtons();
            UpdateCardSelection();
        }

        /// <summary>Tarjetas de «Efectos de la tienda»: una por cada artículo instalado, junto a las demás tarjetas de Temas.</summary>
        private void RebuildStoreEffectTiles()
        {
            StoreEffectTiles.Children.Clear();
            var style = (Style)FindResource("AmbientTile");
            foreach (StoreItem item in StoreCatalog.AllItems)
            {
                if (!StoreCatalog.IsInstalled(item)) continue;

                Color accent;
                try { accent = (Color)ColorConverter.ConvertFromString(item.Color); }
                catch { accent = Color.FromRgb(0x38, 0xBD, 0xF8); }
                Color dark = Color.FromRgb(0x0B, 0x10, 0x20);
                Color end = BlendColors(accent, dark, 0.45);
                var gradient = new LinearGradientBrush(
                    new GradientStopCollection { new GradientStop(dark, 0), new GradientStop(end, 1) },
                    new Point(0, 0), new Point(1, 1));

                string emoji = FxLibrary.Entries.FirstOrDefault(en => en.Id == item.Id)?.Emoji ?? "✦";
                var tile = new Button
                {
                    Style = style,
                    Tag = FxLibrary.ThemeIdFor(item.Id),
                    Content = emoji + " " + item.Name,
                    Background = gradient
                };
                tile.Click += AnimThemeCard_Click;
                StoreEffectTiles.Children.Add(tile);
            }

            bool any = StoreEffectTiles.Children.Count > 0;
            StoreEffectTiles.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            PnlNoStoreEffects.Visibility = any ? Visibility.Collapsed : Visibility.Visible;

            // La lista de tarjetas marcables se vuelve a calcular la próxima vez que se pinte la selección.
            _themeCards = null;
            _animCards = null;
        }

        private static Color BlendColors(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            return Color.FromRgb(
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        private void SelectAnimTheme(string theme)
        {
            bool was = _loading;
            _loading = true;   // seleccionar aquí no debe disparar «aplicar a todos»
            CbAnimTheme.SelectedIndex = 0;
            foreach (System.Windows.Controls.ComboBoxItem item in CbAnimTheme.Items)
                if (string.Equals(item.Tag?.ToString(), theme, StringComparison.Ordinal))
                { CbAnimTheme.SelectedItem = item; break; }
            if (CbAnimTheme.SelectedItem is not System.Windows.Controls.ComboBoxItem selected ||
                !string.Equals(selected.Tag?.ToString(), theme, StringComparison.Ordinal))
            {
                if (FxLegacyThemeMigration.TryGetRecipeId(theme, out string recipeId))
                {
                    string recipeTheme = FxLibrary.ThemeIdFor(recipeId);
                    bool found = false;
                    foreach (System.Windows.Controls.ComboBoxItem item in CbAnimTheme.Items)
                        if (string.Equals(item.Tag?.ToString(), recipeTheme, StringComparison.Ordinal))
                        { CbAnimTheme.SelectedItem = item; found = true; break; }
                    if (!found)
                    {
                        // Efectos clásicos (fx-aurora, fx-rain…): su item del combo usa la etiqueta antigua, no «fxr-…».
                        foreach (System.Windows.Controls.ComboBoxItem item in CbAnimTheme.Items)
                            if (FxLegacyThemeMigration.TryGetRecipeId(item.Tag?.ToString(), out string itemRecipe) &&
                                string.Equals(itemRecipe, recipeId, StringComparison.Ordinal))
                            { CbAnimTheme.SelectedItem = item; break; }
                    }
                }
            }
            _loading = was;
        }

        private void UpdateAnimPauseNote()
        {
            PerformancePlan plan = PerformanceState.Current;
            if (!plan.AmbientFx)
            {
                TxtAnimPauseNote.Text = "Nota: las partículas están desactivadas por el modo Gaming.";
                TxtAnimPauseNote.Visibility = Visibility.Visible;
            }
            else if (plan.ParticleDensity < 1.0)
            {
                TxtAnimPauseNote.Text = "Nota: el modo Ahorro limita los efectos a 30 fps y reduce las partículas.";
                TxtAnimPauseNote.Visibility = Visibility.Visible;
            }
            else TxtAnimPauseNote.Visibility = Visibility.Collapsed;
        }

        /// <summary>Aplica tema + color + velocidad + cantidad de esta página a todos los paneles y lo guarda.</summary>
        private void ApplyAnimationToAll(bool restart)
        {
            string theme = (CbAnimTheme.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "none";
            string color = AnimationThemes.NormalizeColor(TbAnimColor.Text);
            double speed = AnimationThemes.ClampSpeed(SliderAnimSpeed.Value);
            double density = AnimationThemes.ClampDensity(SliderAnimDensity.Value);
            double brightness = AnimationThemes.ClampBrightness(SliderAnimBrightness.Value);
            double size = AnimationThemes.ClampSize(SliderAnimSize.Value);
            double wind = AnimationThemes.ClampWind(SliderAnimWind.Value);
            string layers = AnimationThemes.NormalizeColorList(TbAuroraColors.Text);

            foreach (FencePanel fence in FenceManager.Instance.Fences.ToList())
            {
                try
                {
                    fence.AnimationColor = color;
                    fence.AnimationSpeed = speed;
                    fence.AnimationDensity = density;
                    fence.AnimationBrightness = brightness;
                    fence.AnimationSize = size;
                    fence.AnimationWind = wind;
                    fence.AnimationLayerColors = layers;

                    if (restart || fence.AnimationTheme != theme) fence.ApplyAnimation(theme, synchronizeFxConfiguration: true);
                    else fence.UpdateAnimationTuning();
                }
                catch (Exception ex) { Logger.Warn("No se pudo aplicar la animación a un panel.", ex); }
            }

            FenceManager.Instance.SaveLayout();
            UpdateAnimPauseNote();
            UpdateAnimColorSwatch();
            UpdateAuroraLayerButtons();
            UpdatePreviews();
        }

        private void CbAnimTheme_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_loading) return;
            ApplyAnimationToAll(restart: true);
        }

        private void AnimColor_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_loading || sender is not FrameworkElement fe) return;
            TbAnimColor.Text = AnimationThemes.NormalizeColor(fe.Tag?.ToString());   // "" = Auto
            TbAuroraColors.Text = string.Empty;   // elegir un color único sustituye a las capas
            ApplyAnimationToAll(restart: false);
        }

        private void TbAnimColor_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            TbAnimColor.Text = AnimationThemes.NormalizeColor(TbAnimColor.Text);    // corrige o vacía lo inválido
            ApplyAnimationToAll(restart: false);
        }

        private void SliderAnimSpeed_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbAnimSpeed == null) return;
            TbAnimSpeed.Text = $"{AnimationThemes.ClampSpeed(e.NewValue):0.0}×";
            ApplyAnimationToAll(restart: false);
        }

        // ── Diseño del panel: alineación, etiquetas, bordes y barra de título ──────────────
        private static string TagOf(ComboBox cb, string fallback) => (cb.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? fallback;

        private static void SelectByTag(ComboBox cb, string tag)
        {
            foreach (var o in cb.Items)
                if (o is ComboBoxItem it && string.Equals(it.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase)) { cb.SelectedItem = it; return; }
        }

        /// <summary>Rellena un selector de letra: predeterminada, destacadas por estilo (cada una en su fuente) y todas las instaladas.</summary>
        private static void FillFontCombo(ComboBox cb)
        {
            if (cb.Items.Count > 0) return;

            ComboBoxItem Make(string text, string tag, bool preview)
            {
                var it = new ComboBoxItem { Content = text, Tag = tag, FontSize = 13 };
                if (preview) it.FontFamily = new System.Windows.Media.FontFamily(tag + ", Segoe UI");
                return it;
            }
            ComboBoxItem Header(string text) => new ComboBoxItem
            {
                Content = text, Tag = "__header", IsEnabled = false, FontSize = 10,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x38, 0xBD, 0xF8))
            };

            cb.Items.Add(Make("Predeterminada", "", false));
            foreach (var (group, fonts) in FontChoices.Featured)
            {
                var available = fonts.Where(FontChoices.IsInstalled).ToList();
                if (available.Count == 0) continue;
                cb.Items.Add(Header("── " + group + " ──"));
                foreach (var f in available) cb.Items.Add(Make(f, f, true));
            }
            cb.Items.Add(Header("── Todas las instaladas ──"));
            foreach (var f in FontChoices.Installed()) cb.Items.Add(Make(f, f, true));
        }

        /// <summary>El cuadro cerrado del selector también enseña la letra elegida.</summary>
        private static void ShowFontInCombo(ComboBox cb, string font)
            => cb.FontFamily = FontChoices.Resolve(font, "Segoe UI");

        private void LoadLookControls()
        {
            FillFontCombo(CbTitleFont);
            FillFontCombo(CbLabelFont);
            SelectByTag(CbTitleFont, FenceLook.NormFont(_s.DefaultTitleFont));
            SelectByTag(CbLabelFont, FenceLook.NormFont(_s.DefaultLabelFont));
            ShowFontInCombo(CbTitleFont, _s.DefaultTitleFont);
            ShowFontInCombo(CbLabelFont, _s.DefaultLabelFont);
            SelectByTag(CbIconAlign,  FenceLook.NormH(_s.DefaultIconAlign));
            SelectByTag(CbIconVAlign, FenceLook.NormV(_s.DefaultIconVAlign));
            string lm = FenceLook.NormLabel(_s.DefaultLabelMode);
            RbLabelAlways.IsChecked = lm == "Always";
            RbLabelHover.IsChecked  = lm == "Hover";
            RbLabelHidden.IsChecked = lm == "Hidden";
            SliderBorderWidth.Value  = FenceLook.ClampBorder(_s.DefaultBorderWidth);
            SliderCornerRadius.Value = FenceLook.ClampRadius(_s.DefaultCornerRadius);
            SelectByTag(CbTitleAlign,  FenceLook.NormH(_s.DefaultTitleAlign));
            SliderTitleSize.Value    = FenceLook.ClampTitleSize(_s.DefaultTitleFontSize);
            SelectByTag(CbTitleWeight, FenceLook.NormWeight(_s.DefaultTitleWeight));
            TbTitleTextColor.Text    = AnimationThemes.NormalizeColor(_s.DefaultTitleTextColor);
            UpdateTitleTextColorSwatch();
            CbAccentBar.IsChecked    = _s.DefaultShowAccentBar;
            CbScrollBar.IsChecked    = _s.DefaultShowScrollBar;
            TbBorderWidth.Text  = $"{SliderBorderWidth.Value:0.0} px";
            TbCornerRadius.Text = $"{SliderCornerRadius.Value:0} px";
            TbTitleSize.Text    = $"{SliderTitleSize.Value:0.0}";
        }

        /// <summary>Lee los controles, guarda los valores por defecto (los paneles nuevos los usan) y los aplica a todos los paneles abiertos.</summary>
        private void ApplyLookFromControls()
        {
            if (_loading) return;
            _s.DefaultIconAlign      = FenceLook.NormH(TagOf(CbIconAlign, "Left"));
            _s.DefaultIconVAlign     = FenceLook.NormV(TagOf(CbIconVAlign, "Top"));
            _s.DefaultLabelMode      = RbLabelHidden.IsChecked == true ? "Hidden" : RbLabelHover.IsChecked == true ? "Hover" : "Always";
            _s.DefaultBorderWidth    = FenceLook.ClampBorder(SliderBorderWidth.Value);
            _s.DefaultCornerRadius   = FenceLook.ClampRadius(SliderCornerRadius.Value);
            _s.DefaultTitleAlign     = FenceLook.NormH(TagOf(CbTitleAlign, "Left"));
            _s.DefaultTitleFontSize  = FenceLook.ClampTitleSize(SliderTitleSize.Value);
            _s.DefaultTitleWeight    = FenceLook.NormWeight(TagOf(CbTitleWeight, "Medium"));
            _s.DefaultTitleFont      = FenceLook.NormFont(TagOf(CbTitleFont, ""));
            _s.DefaultLabelFont      = FenceLook.NormFont(TagOf(CbLabelFont, ""));
            ShowFontInCombo(CbTitleFont, _s.DefaultTitleFont);
            ShowFontInCombo(CbLabelFont, _s.DefaultLabelFont);
            _s.DefaultTitleTextColor = AnimationThemes.NormalizeColor(TbTitleTextColor.Text);
            _s.DefaultShowAccentBar  = CbAccentBar.IsChecked == true;
            _s.DefaultShowScrollBar  = CbScrollBar.IsChecked == true;

            TbBorderWidth.Text  = $"{_s.DefaultBorderWidth:0.0} px";
            TbCornerRadius.Text = $"{_s.DefaultCornerRadius:0} px";
            TbTitleSize.Text    = $"{_s.DefaultTitleFontSize:0.0}";
            UpdateTitleTextColorSwatch();

            foreach (var f in FenceManager.Instance.Fences)
            {
                f.IconAlign = _s.DefaultIconAlign;   f.IconVAlign = _s.DefaultIconVAlign;   f.LabelMode = _s.DefaultLabelMode;
                f.PanelBorderWidth = _s.DefaultBorderWidth; f.PanelCornerRadius = _s.DefaultCornerRadius;
                f.TitleAlign = _s.DefaultTitleAlign; f.TitleFontSize = _s.DefaultTitleFontSize; f.TitleWeight = _s.DefaultTitleWeight;
                f.TitleFont = _s.DefaultTitleFont; f.LabelFont = _s.DefaultLabelFont;
                f.TitleTextColor = _s.DefaultTitleTextColor; f.ShowAccentBar = _s.DefaultShowAccentBar;
                f.ShowScrollBar = _s.DefaultShowScrollBar;
                f.ApplyLook();
            }
            AutoSaveSettings();
            FenceManager.Instance.SaveLayout();
        }

        private void LookCb_SelectionChanged(object sender, SelectionChangedEventArgs e) => ApplyLookFromControls();
        private void LookSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ApplyLookFromControls();
        private void LookRb_Checked(object sender, RoutedEventArgs e) => ApplyLookFromControls();
        private void LookCheck_Click(object sender, RoutedEventArgs e) => ApplyLookFromControls();
        private void TbTitleTextColor_LostFocus(object sender, RoutedEventArgs e)
        {
            TbTitleTextColor.Text = AnimationThemes.NormalizeColor(TbTitleTextColor.Text);
            ApplyLookFromControls();
        }

        private void TitleTextColorSwatch_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            e.Handled = true;
            PickTitleTextColor();
        }

        private void BtnTitleTextColor_Click(object sender, RoutedEventArgs e) => PickTitleTextColor();

        /// <summary>El cuadro de color enseña el color elegido (o «Auto» sobre blanco) y su código.</summary>
        private void UpdateTitleTextColorSwatch()
        {
            if (TitleTextColorSwatch == null || TxtTitleTextColor == null) return;
            string hex = AnimationThemes.NormalizeColor(TbTitleTextColor.Text);

            if (hex.Length > 0 && TryParseColor(hex, out var c))
            {
                TitleTextColorSwatch.Background = new SolidColorBrush(c);
                TxtTitleTextColor.Text = hex.ToUpperInvariant();
                // Letra negra o blanca según lo claro que sea el color, para que siempre se lea.
                double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
                TxtTitleTextColor.Foreground = new SolidColorBrush(lum > 0.55 ? Color.FromRgb(0x0F, 0x17, 0x2A) : Colors.White);
            }
            else
            {
                TitleTextColorSwatch.Background = Brushes.White;   // Auto = blanco
                TxtTitleTextColor.Text = "Auto";
                TxtTitleTextColor.Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A));
            }
        }

        private void PickTitleTextColor()
        {
            if (!TryParseColor(AnimationThemes.NormalizeColor(TbTitleTextColor.Text), out var initial)) initial = Colors.White;
            var dlg = new ColorPickerDialog(initial) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;
            Color col = dlg.SelectedColor;
            TbTitleTextColor.Text = $"#{col.R:X2}{col.G:X2}{col.B:X2}";
            ApplyLookFromControls();
        }

        private void BtnTitleTextColorAuto_Click(object sender, RoutedEventArgs e)
        {
            TbTitleTextColor.Text = string.Empty;
            ApplyLookFromControls();
        }

        // ── Skin de imagen ────────────────────────────────────────────────────
        private string _skinFile = "";

        private void LoadSkinControls()
        {
            _skinFile = SkinStore.SafeName(_s.DefaultSkinFile);
            SelectByTag(CbSkinMode,  FenceLook.NormSkinMode(_s.DefaultSkinMode));
            SelectByTag(CbSkinLayer, _s.DefaultSkinInFront ? "Front" : "Back");
            SliderSkinSlice.Value   = FenceLook.ClampSkinSlice(_s.DefaultSkinSlice);
            SliderSkinOpacity.Value = FenceLook.ClampSkinOpacity(_s.DefaultSkinOpacity);
            UpdateSkinLabels();
        }

        private void UpdateSkinLabels()
        {
            TbSkinName.Text = _skinFile.Length > 0 ? "Skin actual: " + _skinFile : "Sin skin";
            TbSkinSlice.Text = $"{SliderSkinSlice.Value:0} px";
            TbSkinOpacity.Text = $"{SliderSkinOpacity.Value * 100:0}%";
        }

        /// <summary>Guarda los valores por defecto (los paneles nuevos los usan) y los aplica a todos los paneles abiertos.</summary>
        private void ApplySkinFromControls()
        {
            if (_loading) return;
            _s.DefaultSkinFile    = _skinFile;
            _s.DefaultSkinMode    = FenceLook.NormSkinMode(TagOf(CbSkinMode, "Stretch"));
            _s.DefaultSkinSlice   = FenceLook.ClampSkinSlice(SliderSkinSlice.Value);
            _s.DefaultSkinOpacity = FenceLook.ClampSkinOpacity(SliderSkinOpacity.Value);
            _s.DefaultSkinInFront = TagOf(CbSkinLayer, "Back") == "Front";
            UpdateSkinLabels();

            foreach (var f in FenceManager.Instance.Fences)
            {
                f.SkinFile = _s.DefaultSkinFile; f.SkinMode = _s.DefaultSkinMode; f.SkinSlice = _s.DefaultSkinSlice;
                f.SkinOpacity = _s.DefaultSkinOpacity; f.SkinInFront = _s.DefaultSkinInFront;
                f.ApplySkin();
            }
            AutoSaveSettings();
            FenceManager.Instance.SaveLayout();
        }

        private void SkinCb_SelectionChanged(object sender, SelectionChangedEventArgs e) => ApplySkinFromControls();
        private void SkinSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbSkinSlice == null || TbSkinOpacity == null) return;
            ApplySkinFromControls();
        }

        private void BtnOpenDecoration_Click(object sender, RoutedEventArgs e) => DecorationWindow.ShowSingleton();

        private void BtnSkinPick_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Elegir skin (PNG con transparencia)",
                Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff"
            };
            if (dlg.ShowDialog(this) != true) return;

            string? name = SkinStore.Import(dlg.FileName);
            if (name == null)
            {
                MessageBox.Show(this, "No se pudo usar esa imagen (formato no válido, vacía o demasiado grande).",
                                "KUID", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _skinFile = name;
            ApplySkinFromControls();
        }

        private void BtnSkinRemove_Click(object sender, RoutedEventArgs e)
        {
            _skinFile = "";
            ApplySkinFromControls();
        }

        /// <summary>Fondo, borde y barra de título transparentes y sin grosor de borde: solo se ve la imagen.</summary>
        private void BtnSkinPure_Click(object sender, RoutedEventArgs e)
        {
            TbBgColor.Text     = "#00000000";
            TbBorderColor.Text = "#00000000";
            TbTitleColor.Text  = "#00000000";
            ApplyToAllFences();
            SliderBorderWidth.Value = 0;   // dispara el cambio de grosor de borde (ya aplica a todos los paneles)
        }

        // ── Capas de color (todos los efectos) ────────────────────────────────
        // Hasta 3 colores que sustituyen la paleta del efecto elegido. «Auto» (vacío) usa los colores propios de cada efecto.
        private static readonly string[] AuroraDefaults = { "#3DFFB0", "#38BDF8", "#A855F7" };   // solo si un efecto no define colores

        private string CurrentTheme() => (CbAnimTheme.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "none";

        /// <summary>Los 3 colores propios del efecto: lo que se ve en «Auto» y el punto de partida al editar una capa.</summary>
        private static string[] ThemeDefaultLayers(string? theme)
        {
            List<string> palette = new();
            try
            {
                if (FxLegacyThemeMigration.TryGetRecipeId(theme, out string recipeId) &&
                    FxLibrary.TryGetBuiltin(recipeId, out FxRecipe recipe))
                    palette = FxLibrary.PaletteOf(recipe);
            }
            catch (Exception ex) { Logger.Debug("No se pudo leer la paleta del efecto.", ex); }
            if (palette.Count == 0) palette.AddRange(AuroraDefaults);

            var res = new string[3];
            for (int i = 0; i < 3; i++) res[i] = palette[i % palette.Count];   // con menos de 3 colores se repiten en ciclo
            return res;
        }

        private string[] CurrentAuroraLayers()
        {
            string[] defaults = ThemeDefaultLayers(CurrentTheme());
            string single = AnimationThemes.NormalizeColor(TbAnimColor.Text);
            var cur = AnimationThemes.NormalizeColorList(TbAuroraColors.Text).Split(',', StringSplitOptions.RemoveEmptyEntries);
            var res = new string[3];
            for (int i = 0; i < 3; i++)
                res[i] = i < cur.Length ? cur[i]
                       : (i == 0 && single.Length > 0 ? single : defaults[i]);
            return res;
        }

        private void UpdateAuroraLayerButtons()
        {
            string theme = CurrentTheme();
            bool custom = AnimationThemes.NormalizeColorList(TbAuroraColors.Text).Length > 0;
            string[] shown = custom ? CurrentAuroraLayers() : ThemeDefaultLayers(theme);
            var buttons = new[] { BtnAuroraLayer1, BtnAuroraLayer2, BtnAuroraLayer3 };
            for (int i = 0; i < 3; i++)
                if (TryParseBrush(shown[i], out var br)) buttons[i].Foreground = br;

            // Todos los efectos se pueden teñir; solo «sin animación» no tiene colores que editar.
            PanelAuroraLayers.Visibility = string.Equals(theme, "none", StringComparison.OrdinalIgnoreCase)
                ? Visibility.Collapsed : Visibility.Visible;
        }

        private void BtnAuroraLayer_Click(object sender, RoutedEventArgs e)
        {
            int idx = sender == BtnAuroraLayer1 ? 0 : sender == BtnAuroraLayer2 ? 1 : 2;
            string[] layers = CurrentAuroraLayers();
            if (!TryParseColor(layers[idx], out var initial)) initial = Color.FromRgb(0x3D, 0xFF, 0xB0);

            var dlg = new ColorPickerDialog(initial) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            Color col = dlg.SelectedColor;
            layers[idx] = $"#{col.R:X2}{col.G:X2}{col.B:X2}";
            TbAuroraColors.Text = string.Join(",", layers);
            ApplyAnimationToAll(restart: false);
        }

        private void BtnAuroraLayersAuto_Click(object sender, RoutedEventArgs e)
        {
            TbAuroraColors.Text = string.Empty;
            ApplyAnimationToAll(restart: false);
        }

        private void SliderAnimBrightness_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbAnimBrightness == null) return;
            TbAnimBrightness.Text = $"{AnimationThemes.ClampBrightness(e.NewValue) * 100:0}%";
            ApplyAnimationToAll(restart: false);
        }

        private void SliderAnimSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbAnimSize == null) return;
            TbAnimSize.Text = $"{AnimationThemes.ClampSize(e.NewValue):0.0}×";
            ApplyAnimationToAll(restart: false);
        }

        private void SliderAnimWind_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbAnimWind == null) return;
            TbAnimWind.Text = $"{(int)Math.Round(AnimationThemes.ClampWind(e.NewValue) * 100):+0;-0;0}%";
            ApplyAnimationToAll(restart: false);
        }

        private void SliderAnimDensity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbAnimDensity == null) return;
            TbAnimDensity.Text = $"{AnimationThemes.ClampDensity(e.NewValue):0.0}×";
            ApplyAnimationToAll(restart: false);
        }

        /// <summary>Preset animado: colores (como los temas rápidos) + tema de partículas con sus valores por defecto.</summary>
        private void ApplyAnimPreset(string bg, string border, string title, string theme, string animColor)
        {
            ApplyTheme(bg, border, title);

            bool was = _loading;
            _loading = true;
            SelectAnimTheme(theme);
            TbAnimColor.Text        = animColor;
            SliderAnimSpeed.Value   = 1.0;
            SliderAnimDensity.Value = 1.0;
            TbAnimSpeed.Text        = "1.0×";
            TbAnimDensity.Text      = "1.0×";
            _loading = was;

            ApplyAnimationToAll(restart: true);
        }

        private void AnimTheme_Rain(object s,   RoutedEventArgs e) => ApplyAnimPreset("#CC060F1E", "#FF00D4FF", "#FF08162B", "fx-rain",      "#00D4FF");
        private void AnimTheme_Embers(object s, RoutedEventArgs e) => ApplyAnimPreset("#CC1E0A06", "#FFFF8A3D", "#FF2B0F08", "fx-embers",    "");
        private void AnimTheme_Snow(object s,   RoutedEventArgs e) => ApplyAnimPreset("#CC0D1B2E", "#FF9CC8FF", "#FF10223A", "fx-snow",      "#FFFFFF");
        private void AnimTheme_Aurora(object s, RoutedEventArgs e) => ApplyAnimPreset("#CC07161A", "#FF3DFFB0", "#FF0A2228", "fx-aurora",    "");
        private void AnimTheme_Stars(object s,  RoutedEventArgs e) => ApplyAnimPreset("#E8050512", "#FFC9B8FF", "#FF080818", "fx-starfield", "#FFFFE0");

        /// <summary>Quita la animación de todos los paneles sin tocar los colores.</summary>
        private void AnimTheme_None(object s, RoutedEventArgs e)
        {
            SelectAnimTheme("none");
            ApplyAnimationToAll(restart: true);
        }
    }
}
