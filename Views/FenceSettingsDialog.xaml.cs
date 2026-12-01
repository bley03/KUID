using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using Brush  = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;

namespace KUID.Views
{
    public partial class FenceSettingsDialog : Window
    {
        private readonly FencePanel _fence;
        private bool _loading = true;

        public FenceSettingsDialog(FencePanel fence)
        {
            Logger.Info("Diálogo: InitializeComponent...");
            InitializeComponent();
            Logger.Info("Diálogo: InitializeComponent OK; LoadSettings...");
            _fence = fence;
            LoadSettings();
            _loading = false;
            Logger.Info("Diálogo: LoadSettings OK.");
        }

        // ── Draggable title bar ────────────────────────────────────────────────
        private void TitleBar_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
                DragMove();
        }

        private void LoadSettings()
        {
            SliderOpacity.Value = _fence.Opacity;
            TbOpacity.Text = $"{_fence.Opacity * 100:0}%";

            TbBgColor.Text     = ColorToHex(_fence.MainBorder.Background);
            TbBorderColor.Text = ColorToHex(_fence.MainBorder.BorderBrush);
            TbTitleColor.Text  = ColorToHex(_fence.TitleBar.Background);
            UpdatePreviews();

            switch (_fence.Mode)
            {
                case FenceMode.Static:    RbStatic.IsChecked    = true; break;
                case FenceMode.AutoRoll:  RbAutoRoll.IsChecked  = true; break;
                case FenceMode.Collapsed: RbCollapsed.IsChecked = true; break;
            }

            switch (_fence.IconSize)
            {
                case IconSize.Small:  RbSmall.IsChecked  = true; break;
                case IconSize.Medium: RbMedium.IsChecked = true; break;
                case IconSize.Large:  RbLarge.IsChecked  = true; break;
            }

            CbLocked.IsChecked    = _fence.IsLocked;
            CbPinned.IsChecked    = _fence.IsPinned;
            CbShowTitle.IsChecked = _fence.ShowTitle;

            // Efectos disponibles: los básicos y los de la tienda que el usuario tenga instalados.
            foreach (var fx in FxLibrary.AvailableEntries())
                CbAnimation.Items.Add(new System.Windows.Controls.ComboBoxItem { Tag = FxLibrary.ThemeIdFor(fx.Id), Content = fx.Emoji + "  " + fx.Name });

            // Mods del usuario (carpeta Mods): cada .kuid aparece como un tema más.
            try
            {
                string modsDir = FencePanel.ModsFolderPath;
                if (ModsFeature.Enabled && System.IO.Directory.Exists(modsDir))
                    foreach (string file in System.IO.Directory.GetFiles(modsDir, "*.kuid"))
                    {
                        string modName = System.IO.Path.GetFileNameWithoutExtension(file);
                        CbAnimation.Items.Add(new System.Windows.Controls.ComboBoxItem { Tag = modName, Content = "📦  " + modName });
                    }

                foreach (var ue in FxLibrary.ListUserEffects(modsDir))
                {
                    if (FxLibrary.TryGetBuiltin(ue.Id, out _)) continue;
                    CbAnimation.Items.Add(new System.Windows.Controls.ComboBoxItem { Tag = FxLibrary.ThemeIdFor(ue.Id), Content = "📦  " + ue.Name });
                }
            }
            catch (System.Exception ex) { Logger.Warn("No se pudo listar los mods de animación.", ex); }

            // Select animation theme in ComboBox
            string selectedTheme = _fence.FxConfiguration.RecipeId.Length > 0
                ? FxLibrary.ThemeIdFor(_fence.FxConfiguration.RecipeId)
                : _fence.AnimationTheme;
            foreach (System.Windows.Controls.ComboBoxItem item in CbAnimation.Items)
                if (item.Tag?.ToString() == selectedTheme)
                { CbAnimation.SelectedItem = item; break; }
            if (CbAnimation.SelectedIndex < 0 && FxLegacyThemeMigration.TryGetRecipeId(selectedTheme, out string migratedRecipeId))
            {
                string migratedThemeId = FxLibrary.ThemeIdFor(migratedRecipeId);
                foreach (System.Windows.Controls.ComboBoxItem item in CbAnimation.Items)
                    if (item.Tag?.ToString() == migratedThemeId) { CbAnimation.SelectedItem = item; break; }
            }
            if (CbAnimation.SelectedIndex < 0) CbAnimation.SelectedIndex = 0;

            // Personalización de la animación
            TbAnimColor.Text            = _fence.AnimationColor;
            SliderAnimSpeed.Value       = _fence.AnimationSpeed;
            SliderAnimDensity.Value     = _fence.AnimationDensity;
            TbAnimSpeed.Text            = $"{_fence.AnimationSpeed:0.0}×";
            TbAnimDensity.Text          = $"{_fence.AnimationDensity:0.0}×";
            TxtAnimPlanNote.Visibility  = PerformanceState.Current.Animations ? Visibility.Collapsed : Visibility.Visible;
        }

        // ── Events ─────────────────────────────────────────────────────────────
        private void SliderOpacity_ValueChanged(object sender,
            System.Windows.RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbOpacity == null) return;
            TbOpacity.Text = $"{SliderOpacity.Value * 100:0}%";
            _fence.Opacity = SliderOpacity.Value;
            Save();
        }

        private void TbBgColor_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_loading || BgPreview == null) return;
            if (TryParseBrush(TbBgColor.Text, out var brush))
            {
                _fence.MainBorder.Background = brush!;
                BgPreview.Background = brush;
                Save();
            }
        }

        private void TbBorderColor_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_loading || BorderPreview == null) return;
            if (TryParseBrush(TbBorderColor.Text, out var brush))
            {
                _fence.MainBorder.BorderBrush = brush!;
                _fence.ApplyColorFinish();
                BorderPreview.Background = brush!;
                Save();
            }
        }

        private void TbTitleColor_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_loading || TitlePreview == null) return;
            if (TryParseBrush(TbTitleColor.Text, out var brush))
            {
                _fence.TitleBar.Background = brush!;
                TitlePreview.Background = brush!;
                Save();
            }
        }

        private void RbMode_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            if (RbStatic.IsChecked    == true) _fence.Mode = FenceMode.Static;
            else if (RbAutoRoll.IsChecked == true) _fence.Mode = FenceMode.AutoRoll;
            else _fence.Mode = FenceMode.Collapsed;
            _fence.ApplyMode();
            Save();
        }

        private void RbIconSize_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            if (RbSmall.IsChecked  == true) _fence.IconSize = IconSize.Small;
            else if (RbLarge.IsChecked == true) _fence.IconSize = IconSize.Large;
            else _fence.IconSize = IconSize.Medium;
            _fence.ApplyIconSize();
            Save();
        }

        // ── Themes ─────────────────────────────────────────────────────────────
        private void ApplyTheme(string bg, string border, string title)
        {
            _loading = true;
            TbBgColor.Text     = bg;
            TbBorderColor.Text = border;
            TbTitleColor.Text  = title;
            _loading = false;

            TryParseBrush(bg,     out var bgBrush);
            TryParseBrush(border, out var borBrush);
            TryParseBrush(title,  out var titBrush);

            _fence.MainBorder.Background  = bgBrush!;
            _fence.MainBorder.BorderBrush = borBrush!;
            _fence.ApplyColorFinish();
            _fence.TitleBar.Background    = titBrush!;
            BgPreview.Background     = bgBrush!;
            BorderPreview.Background  = borBrush!;
            TitlePreview.Background   = titBrush!;
            Save();
        }

        private void Theme_Dark(object s, RoutedEventArgs e)   => ApplyTheme("#CC1E1E2E","#FF5A5A7A","#FF1A1A30");
        private void Theme_Blue(object s, RoutedEventArgs e)   => ApplyTheme("#CC0D1B3E","#FF5B9CF6","#FF0F1F4A");
        private void Theme_Green(object s, RoutedEventArgs e)  => ApplyTheme("#CC0D2B1E","#FF4EC9A0","#FF0F3020");
        private void Theme_Red(object s, RoutedEventArgs e)    => ApplyTheme("#CC2B0D0D","#FFF06060","#FF3A0F0F");
        private void Theme_Purple(object s, RoutedEventArgs e) => ApplyTheme("#CC1A0D2B","#FFA855F7","#FF200F38");
        private void Theme_Night(object s, RoutedEventArgs e)  => ApplyTheme("#E8060614","#FF3A6090","#FF080818");

        // ── Delete / Reset ─────────────────────────────────────────────────────
        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("¿Eliminar este fence permanentemente?\nEsta acción no se puede deshacer.",
                "AppFence — Confirmar eliminación",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                FenceManager.Instance.RemoveFence(_fence);
                this.Close();
            }
        }

        private void BtnReset_Click(object sender, RoutedEventArgs e)
        {
            _loading = true;
            SliderOpacity.Value    = 0.92;
            TbBgColor.Text         = "#CC1E1E2E";
            TbBorderColor.Text     = "#FF5B9CF6";
            TbTitleColor.Text      = "#FF1A1A30";
            RbAutoRoll.IsChecked   = true;
            RbMedium.IsChecked     = true;
            _loading = false;

            _fence.Opacity  = 0.92;
            _fence.Mode     = FenceMode.AutoRoll;
            _fence.IconSize = IconSize.Medium;
            TryParseBrush("#CC1E1E2E", out var bg);
            TryParseBrush("#FF5B9CF6", out var br);
            TryParseBrush("#FF1A1A30", out var ti);
            _fence.MainBorder.Background  = bg!;
            _fence.MainBorder.BorderBrush = br!;
            _fence.ApplyColorFinish();
            _fence.TitleBar.Background    = ti!;
            _fence.ApplyMode();
            _fence.ApplyIconSize();
            UpdatePreviews();
            Save();
        }

        // ── Lock / Pin ─────────────────────────────────────────────────────────
        private void CbLocked_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _fence.IsLocked = CbLocked.IsChecked == true;
            _fence.ApplyLocked();
            Save();
        }

        private void CbPinned_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _fence.IsPinned = CbPinned.IsChecked == true;
            _fence.ApplyPin();
            Save();
        }

        private void CbShowTitle_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _fence.ShowTitle = CbShowTitle.IsChecked == true;
            _fence.ApplyShowTitle();
            Save();
        }

        private void CbAnimation_SelectionChanged(object sender,
            System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_loading || CbAnimation.SelectedItem is not System.Windows.Controls.ComboBoxItem item) return;
            _fence.AnimationTheme = item.Tag?.ToString() ?? "none";
            _fence.ApplyAnimation(_fence.AnimationTheme, synchronizeFxConfiguration: true);
            Save();
        }

        // ── Personalización de animaciones ─────────────────────────────────────
        private void AnimColor_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_loading || sender is not FrameworkElement fe) return;
            string hex = AnimationThemes.NormalizeColor(fe.Tag?.ToString());   // "" = Auto
            _fence.AnimationColor = hex;
            TbAnimColor.Text = hex;
            _fence.UpdateAnimationTuning();
            Save();
        }

        private void TbAnimColor_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            string hex = AnimationThemes.NormalizeColor(TbAnimColor.Text);
            TbAnimColor.Text = hex;                       // corrige o vacía lo que no sea un color válido
            _fence.AnimationColor = hex;
            _fence.UpdateAnimationTuning();
            Save();
        }

        private void SliderAnimSpeed_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbAnimSpeed == null) return;
            double v = AnimationThemes.ClampSpeed(e.NewValue);
            _fence.AnimationSpeed = v;
            TbAnimSpeed.Text = $"{v:0.0}×";
            _fence.UpdateAnimationTuning();
            Save();
        }

        private void SliderAnimDensity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbAnimDensity == null) return;
            double v = AnimationThemes.ClampDensity(e.NewValue);
            _fence.AnimationDensity = v;
            TbAnimDensity.Text = $"{v:0.0}×";
            _fence.UpdateAnimationTuning();
            Save();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => this.Close();

        // ── Helpers ────────────────────────────────────────────────────────────
        private void Save() => FenceManager.Instance.SaveLayout();

        private void UpdatePreviews()
        {
            if (BgPreview == null) return;
            TryParseBrush(TbBgColor.Text,     out var bg); BgPreview.Background    = bg!;
            TryParseBrush(TbBorderColor.Text, out var br); BorderPreview.Background = br!;
            TryParseBrush(TbTitleColor.Text,  out var ti); TitlePreview.Background  = ti!;
        }

        private static bool TryParseBrush(string hex, out SolidColorBrush brush)
        {
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(hex)!;
                brush = new SolidColorBrush(c);
                return true;
            }
            catch (System.Exception err) { Logger.Debug("Color no válido", err); brush = new SolidColorBrush(Colors.Gray); return false; }
        }

        private static string ColorToHex(System.Windows.Media.Brush? brush)
        {
            if (brush is SolidColorBrush scb)
            {
                var c = scb.Color;
                return $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
            }
            return "#CC1E1E2E";
        }
    }
}
