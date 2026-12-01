using KUID.Services;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace KUID.Views
{
    // Borde animado: anima el resplandor neón (Acabados de color). Global: se aplica a todos los paneles.
    public partial class GlobalSettingsWindow
    {
        private void LoadBorderAnimSettings()
        {
            bool prev = _loading;
            _loading = true;
            string style = ColorFinishAnim.Norm(_s.ColorAnimStyle);
            CbBorderAnim.IsChecked = style != ColorFinishAnim.Off;
            string pick = style == ColorFinishAnim.Off ? ColorFinishAnim.Breath : style;
            foreach (ComboBoxItem item in CbBorderAnimStyle.Items)
                if ((string)item.Tag == pick) { CbBorderAnimStyle.SelectedItem = item; break; }
            SliderBorderAnimSpeed.Value = ColorFinishAnim.ClampSpeed(_s.ColorAnimSpeed);
            UpdateBorderAnimUi();
            _loading = prev;
        }

        private void UpdateBorderAnimUi()
        {
            if (BorderAnimOptions == null) return;
            bool on = CbBorderAnim.IsChecked == true;
            BorderAnimOptions.IsEnabled = on;
            BorderAnimOptions.Opacity = on ? 1.0 : 0.5;
            TbBorderAnimSpeed.Text = SliderBorderAnimSpeed.Value.ToString("0.0", CultureInfo.InvariantCulture) + "×";
        }

        private void SetBorderAnim()
        {
            bool on = CbBorderAnim.IsChecked == true;
            string tag = (CbBorderAnimStyle.SelectedItem as ComboBoxItem)?.Tag as string ?? ColorFinishAnim.Breath;
            _s.ColorAnimStyle = on ? ColorFinishAnim.Norm(tag) : ColorFinishAnim.Off;

            // La animación vive sobre el resplandor: al activarla se enciende el resplandor (y su interruptor en Aspecto).
            if (on && !_s.ColorNeonGlow)
            {
                _s.ColorNeonGlow = true;
                CbNeonGlow.IsChecked = true;
                UpdateFinishUi();
                UpdatePalHint();
            }

            UpdateBorderAnimUi();
            ApplyFinishToAllFences();
            AutoSaveSettings();
        }

        private void CbBorderAnim_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            SetBorderAnim();
        }

        private void CbBorderAnimStyle_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Durante InitializeComponent el control de velocidad aún no existe.
            if (_loading || SliderBorderAnimSpeed == null || CbBorderAnim.IsChecked != true) return;
            SetBorderAnim();
        }

        private void SliderBorderAnimSpeed_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbBorderAnimSpeed == null) return;
            UpdateBorderAnimUi();
            _s.ColorAnimSpeed = Math.Round(ColorFinishAnim.ClampSpeed(SliderBorderAnimSpeed.Value), 2);
            ApplyFinishToAllFences();
            AutoSaveSettings();
        }
    }
}
