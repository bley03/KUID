using KUID.Models;
using KUID.Services;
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
            // Mods del usuario (carpeta Mods): cada .kuid aparece como un tema más.
            AddModThemeItems();

            // Valores actuales: los del primer panel (normalmente todos comparten animación).
            FencePanel? first = FenceManager.Instance.Fences.FirstOrDefault();
            SelectAnimTheme(first?.AnimationTheme ?? "none");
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
                        CbAnimTheme.Items.Add(new System.Windows.Controls.ComboBoxItem { Tag = modName, Content = "📦  " + modName });
                    }
            }
            catch (Exception ex) { Logger.Warn("No se pudo listar los mods de animación.", ex); }
        }

        /// <summary>Vuelve a leer la carpeta Mods sin cambiar el tema elegido ni reiniciar animaciones (lo usa la tienda).</summary>
        private void RefreshModThemeItems()
        {
            bool was = _loading;
            _loading = true;   // reconstruir la lista no debe disparar «aplicar a todos»
            try
            {
                string current = (CbAnimTheme.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "none";
                for (int i = CbAnimTheme.Items.Count - 1; i >= 0; i--)
                    if (CbAnimTheme.Items[i] is System.Windows.Controls.ComboBoxItem ci &&
                        ci.Content is string label && label.StartsWith("📦", StringComparison.Ordinal))
                        CbAnimTheme.Items.RemoveAt(i);
                AddModThemeItems();
                SelectAnimTheme(current);
            }
            catch (Exception ex) { Logger.Warn("No se pudo refrescar la lista de temas.", ex); }
            finally { _loading = was; }
        }

        private void SelectAnimTheme(string theme)
        {
            bool was = _loading;
            _loading = true;   // seleccionar aquí no debe disparar «aplicar a todos»
            CbAnimTheme.SelectedIndex = 0;
            foreach (System.Windows.Controls.ComboBoxItem item in CbAnimTheme.Items)
                if (string.Equals(item.Tag?.ToString(), theme, StringComparison.Ordinal))
                { CbAnimTheme.SelectedItem = item; break; }
            _loading = was;
        }

        private void UpdateAnimPauseNote()
        {
            TxtAnimPauseNote.Visibility = PerformanceState.Current.Animations ? Visibility.Collapsed : Visibility.Visible;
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

                    if (restart || fence.AnimationTheme != theme) fence.ApplyAnimation(theme);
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

        private void LoadLookControls()
        {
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
            _s.DefaultTitleTextColor = AnimationThemes.NormalizeColor(TbTitleTextColor.Text);
            _s.DefaultShowAccentBar  = CbAccentBar.IsChecked == true;
            _s.DefaultShowScrollBar  = CbScrollBar.IsChecked == true;

            TbBorderWidth.Text  = $"{_s.DefaultBorderWidth:0.0} px";
            TbCornerRadius.Text = $"{_s.DefaultCornerRadius:0} px";
            TbTitleSize.Text    = $"{_s.DefaultTitleFontSize:0.0}";

            foreach (var f in FenceManager.Instance.Fences)
            {
                f.IconAlign = _s.DefaultIconAlign;   f.IconVAlign = _s.DefaultIconVAlign;   f.LabelMode = _s.DefaultLabelMode;
                f.PanelBorderWidth = _s.DefaultBorderWidth; f.PanelCornerRadius = _s.DefaultCornerRadius;
                f.TitleAlign = _s.DefaultTitleAlign; f.TitleFontSize = _s.DefaultTitleFontSize; f.TitleWeight = _s.DefaultTitleWeight;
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

        private void BtnTitleTextColor_Click(object sender, RoutedEventArgs e)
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

        // ── Capas de la aurora ────────────────────────────────────────────────
        private static readonly string[] AuroraDefaults = { "#3DFFB0", "#38BDF8", "#A855F7" };

        private string[] CurrentAuroraLayers()
        {
            var cur = AnimationThemes.NormalizeColorList(TbAuroraColors.Text).Split(',', StringSplitOptions.RemoveEmptyEntries);
            var res = new string[3];
            for (int i = 0; i < 3; i++)
                res[i] = i < cur.Length ? cur[i]
                       : (i == 0 && AnimationThemes.NormalizeColor(TbAnimColor.Text).Length > 0 ? AnimationThemes.NormalizeColor(TbAnimColor.Text) : AuroraDefaults[i]);
            return res;
        }

        private void UpdateAuroraLayerButtons()
        {
            string[] layers = CurrentAuroraLayers();
            bool custom = AnimationThemes.NormalizeColorList(TbAuroraColors.Text).Length > 0;
            var buttons = new[] { BtnAuroraLayer1, BtnAuroraLayer2, BtnAuroraLayer3 };
            for (int i = 0; i < 3; i++)
            {
                if (TryParseBrush(custom ? layers[i] : AuroraDefaults[i], out var br)) buttons[i].Foreground = br;
            }
            string anim = (CbAnimTheme.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "none";
            PanelAuroraLayers.Visibility = anim == "fx-aurora" ? Visibility.Visible : Visibility.Collapsed;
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
