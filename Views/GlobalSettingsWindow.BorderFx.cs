using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace KUID.Views
{
    // Efecto de borde global: se aplica a TODOS los paneles (igual que los temas) y es independiente del tema animado.
    public partial class GlobalSettingsWindow
    {
        private void LoadBorderFxSettings()
        {
            foreach (var style in FxBorderSettings.Styles)
                CbBorderFxStyle.Items.Add(new ComboBoxItem { Tag = style.Id, Content = style.Name });

            FxBorderSettings current = FenceManager.Instance.Fences.FirstOrDefault()?.BorderFx.Copy() ?? new FxBorderSettings();
            current.Sanitize();

            CbBorderFx.IsChecked = current.Enabled;
            foreach (ComboBoxItem item in CbBorderFxStyle.Items)
                if ((string)item.Tag == current.Style) { CbBorderFxStyle.SelectedItem = item; break; }
            if (CbBorderFxStyle.SelectedItem == null && CbBorderFxStyle.Items.Count > 0) CbBorderFxStyle.SelectedIndex = 0;
            TbBorderFxColor.Text = current.Color;
            SliderBorderFxIntensity.Value = current.Intensity;
            SliderBorderFxSpeed.Value = current.Speed;
            SliderBorderFxWidth.Value = current.Width;
            UpdateBorderFxLabels();
            BorderFxOptions.IsEnabled = current.Enabled;
            BorderFxOptions.Opacity = current.Enabled ? 1.0 : 0.5;
        }

        private void UpdateBorderFxLabels()
        {
            TbBorderFxIntensity.Text = SliderBorderFxIntensity.Value.ToString("0.0", CultureInfo.InvariantCulture) + "×";
            TbBorderFxSpeed.Text = SliderBorderFxSpeed.Value.ToString("0.0", CultureInfo.InvariantCulture) + "×";
            TbBorderFxWidth.Text = SliderBorderFxWidth.Value.ToString("0.0", CultureInfo.InvariantCulture) + "×";
        }

        private FxBorderSettings ReadBorderFxSettings()
        {
            var settings = new FxBorderSettings
            {
                Enabled = CbBorderFx.IsChecked == true,
                Style = (CbBorderFxStyle.SelectedItem as ComboBoxItem)?.Tag as string ?? FxBorderSettings.StyleComet,
                Color = TbBorderFxColor.Text ?? string.Empty,
                Intensity = SliderBorderFxIntensity.Value,
                Speed = SliderBorderFxSpeed.Value,
                Width = SliderBorderFxWidth.Value
            };
            settings.Sanitize();   // un color a medio escribir queda vacío = automático hasta que sea válido
            return settings;
        }

        private void ApplyBorderFxToAll()
        {
            if (_loading) return;
            FxBorderSettings settings = ReadBorderFxSettings();
            foreach (var fence in FenceManager.Instance.Fences)
                fence.SetBorderFx(settings);
        }

        private void CbBorderFx_Click(object sender, RoutedEventArgs e)
        {
            bool on = CbBorderFx.IsChecked == true;
            BorderFxOptions.IsEnabled = on;
            BorderFxOptions.Opacity = on ? 1.0 : 0.5;
            ApplyBorderFxToAll();
        }

        private void CbBorderFxStyle_SelectionChanged(object sender, SelectionChangedEventArgs e) => ApplyBorderFxToAll();

        private void TbBorderFxColor_TextChanged(object sender, TextChangedEventArgs e) => ApplyBorderFxToAll();

        private void BtnBorderFxAuto_Click(object sender, RoutedEventArgs e) => TbBorderFxColor.Text = string.Empty;

        private void BorderFxSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded && _loading) return;
            UpdateBorderFxLabels();
            ApplyBorderFxToAll();
        }
    }
}
