using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace KUID.Views
{
    /// <summary>Cuadro mínimo para pedir un valor (porcentaje de tamaño, grados de rotación…).</summary>
    internal static class PromptDialog
    {
        public static string? Ask(string title, string label, string initial)
        {
            var tb = new TextBox { Text = initial, MinWidth = 220, Margin = new Thickness(0, 8, 0, 14) };
            var ok = new Button { Content = "Aceptar", IsDefault = true, MinWidth = 84, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Cancelar", IsCancel = true, MinWidth = 84 };

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);

            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(new TextBlock { Text = label });
            panel.Children.Add(tb);
            panel.Children.Add(buttons);

            var win = new Window
            {
                Title = title,
                Content = panel,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Topmost = true
            };

            bool accepted = false;
            ok.Click += (_, _) => { accepted = true; win.Close(); };
            win.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
            win.ShowDialog();
            return accepted ? tb.Text : null;
        }

        /// <summary>Acepta «125», «125 %», «45°», «1,5».</summary>
        public static bool TryParseNumber(string? text, out double value)
        {
            string s = (text ?? "").Replace("%", "").Replace("°", "").Trim().Replace(',', '.');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                   && !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
