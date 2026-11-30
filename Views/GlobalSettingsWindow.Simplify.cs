using KUID.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace KUID.Views
{
    // Rediseño: tarjeta "Tu estilo actual" en Inicio y vista Simple / Completa.
    public partial class GlobalSettingsWindow
    {
        private static readonly Dictionary<string, string> ThemeNames = new()
        {
            ["dark"] = "Oscuro", ["blue"] = "Azul", ["green"] = "Verde",
            ["red"] = "Rojo", ["purple"] = "Morado", ["oled"] = "Noche",
        };

        // Tarjetas que solo aparecen en la vista Completa (se identifican por su título).
        private static readonly HashSet<string> AdvancedCards = new()
        {
            "Colores personalizados", "Animación de los paneles", "Imán y cuadrícula",
            "Para jugadores", "Copias automáticas",
        };

        private void UpdateHero()
        {
            if (TbHeroTheme == null || HeroPanel == null || HeroTitle == null) return;

            string name = "Personalizado";
            foreach (var kv in ThemePresets)
                if (Rgb6(TbBgColor.Text) == Rgb6(kv.Value.Bg) && Rgb6(TbBorderColor.Text) == Rgb6(kv.Value.Border)
                    && Rgb6(TbTitleColor.Text) == Rgb6(kv.Value.Title)) { name = ThemeNames[kv.Key]; break; }

            string anim = "none", animName = "";
            if (CbAnimTheme.SelectedItem is ComboBoxItem it)
            {
                anim = it.Tag?.ToString() ?? "none";
                animName = new string((it.Content?.ToString() ?? "").SkipWhile(c => !char.IsLetterOrDigit(c)).ToArray()).Trim();
            }
            TbHeroTheme.Text = anim == "none" || animName.Length == 0 ? name : name + " · " + animName;

            if (TryParseBrush(TbBgColor.Text, out var bg)) HeroPanel.Background = bg;
            if (TryParseBrush(TbBorderColor.Text, out var br)) HeroPanel.BorderBrush = br;
            if (TryParseBrush(TbTitleColor.Text, out var ti)) HeroTitle.Background = ti;
        }

        private void InitializeViewMode()
        {
            if (RbViewSimple == null || RbViewFull == null) return;
            _loading = true;
            RbViewSimple.IsChecked = _s.SettingsSimpleView;
            RbViewFull.IsChecked = !_s.SettingsSimpleView;
            _loading = false;
            ApplyViewMode(_s.SettingsSimpleView);
        }

        private void ViewMode_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading || RbViewSimple == null) return;
            bool simple = RbViewSimple.IsChecked == true;
            _s.SettingsSimpleView = simple;
            ApplyViewMode(simple);
            AutoSaveSettings();
        }

        private void ApplyViewMode(bool simple)
        {
            foreach (var page in new Panel?[] { PageAppearance, EffectsLibraryPanel, PageBehavior, PagePerformance, PageSystem })
            {
                if (page == null) continue;
                foreach (var card in page.Children.OfType<Border>())
                {
                    string? title = FirstText(card);
                    if (title != null && AdvancedCards.Contains(title))
                        card.Visibility = simple ? Visibility.Collapsed : Visibility.Visible;
                }
            }
        }

        private static string? FirstText(DependencyObject parent)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is TextBlock tb) return tb.Text;
                if (child is DependencyObject d && FirstText(d) is string s) return s;
            }
            return null;
        }
    }
}
