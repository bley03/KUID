using KUID.Models;
using KUID.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KUID.Views
{
    // Paletas por estilo (Clásicos · Mate · Neón · Perlados · Míos) y acabados opcionales (neón / perlado).
    // Los colores siguen guardándose como #AARRGGBB normales: nada de lo ya guardado cambia. Los acabados
    // son capas aparte del panel y arrancan apagados.
    public partial class GlobalSettingsWindow
    {
        private const int MaxCustomSwatches = 10;
        private string _palTab = "classic";

        private readonly record struct Sw(string Hex, string Name);

        // Orden de cada estilo: [0] fondo, [1] borde, [2] barra de título.
        private static readonly Dictionary<string, Sw[][]> StylePalettes = new()
        {
            ["classic"] = new[]
            {
                new Sw[] { new("#E81E1E2E","Medianoche"), new("#CC1E2A3A","Pizarra"), new("#CC1E3A2A","Bosque"), new("#CC3A1E1E","Carmesí"), new("#CC2E1E3A","Ciruela"),
                           new("#E8111827","Noche"), new("#CC2A1A0E","Ámbar"), new("#CC0E2A28","Océano"), new("#EE0F0F13","Obsidiana"), new("#99FFFFFF","Cristal") },
                new Sw[] { new("#FF3B82F6","Azul"), new("#FF10B981","Esmeralda"), new("#FFEF4444","Rojo"), new("#FFFF8A3D","Naranja"), new("#FF8B5CF6","Violeta"),
                           new("#FF38BDF8","Cielo"), new("#FF64748B","Pizarra"), new("#FF22C55E","Verde"), new("#FFFFFFFF","Blanco"), new("#FF475569","Grafito") },
                new Sw[] { new("#FF161622","Índigo"), new("#FF162230","Petróleo"), new("#FF163022","Pino"), new("#FF301616","Granate"), new("#FF2B0F08","Brasa"),
                           new("#FF221630","Uva"), new("#FF0F131C","Marino"), new("#FF221408","Cobre"), new("#FF0B0B0E","Negro"), new("#FF283548","Acero") },
            },
            ["mate"] = new[]
            {
                new Sw[] { new("#FF23262B","Grafito"), new("#FF2A3038","Pizarra mate"), new("#FF2B332D","Salvia"), new("#FF3A2E2B","Arcilla"), new("#FF332D38","Malva"),
                           new("#FF38342B","Arena oscura"), new("#FF263040","Azul humo"), new("#FF36262C","Vino apagado"), new("#FF17181A","Carbón"), new("#FF5A5651","Gris cálido") },
                new Sw[] { new("#FF6B7A8F","Acero"), new("#FF7C8F7A","Salvia"), new("#FFA08B7A","Arcilla"), new("#FF9A8CA8","Malva"), new("#FFB5A58C","Arena"),
                           new("#FF8A8F96","Gris"), new("#FFC4B5A0","Lino"), new("#FF7A8FA6","Azul polvo"), new("#FF8E7C84","Rosa polvo"), new("#FFD6D2CA","Hueso") },
                new Sw[] { new("#FF1E2125","Grafito"), new("#FF262B31","Pizarra"), new("#FF252D27","Salvia"), new("#FF302827","Arcilla"), new("#FF2B2630","Malva"),
                           new("#FF2F2C26","Arena"), new("#FF212A38","Azul humo"), new("#FF2E2127","Vino"), new("#FF121314","Carbón"), new("#FF3A3F46","Gris") },
            },
            ["neon"] = new[]
            {
                new Sw[] { new("#FF0A0A14","Negro azulado"), new("#FF0B1020","Medianoche"), new("#FF08140F","Selva"), new("#FF160A12","Burdeos"), new("#FF120A1E","Ultravioleta"),
                           new("#FF0A1618","Abismo"), new("#FF140F06","Ámbar oscuro"), new("#FF000000","Negro"), new("#FF0D0D1A","Cosmos"), new("#FF10101C","Neblina") },
                new Sw[] { new("#FF00F0FF","Cian"), new("#FFFF2BD6","Magenta"), new("#FF39FF14","Verde ácido"), new("#FFFF6A00","Naranja eléctrico"), new("#FFFFF01F","Limón"),
                           new("#FF9D4DFF","Violeta"), new("#FFFF3860","Rojo neón"), new("#FF00FFA3","Menta"), new("#FF2D6BFF","Azul eléctrico"), new("#FFFFFFFF","Blanco") },
                new Sw[] { new("#FF05161A","Cian oscuro"), new("#FF1A0516","Magenta oscuro"), new("#FF0A1A06","Verde oscuro"), new("#FF1A0D05","Naranja oscuro"), new("#FF1A1805","Limón oscuro"),
                           new("#FF10051F","Violeta oscuro"), new("#FF1F050C","Rojo oscuro"), new("#FF051A12","Menta oscura"), new("#FF050D1F","Azul oscuro"), new("#FF000000","Negro") },
            },
            ["pearl"] = new[]
            {
                new Sw[] { new("#FF3A3040","Perla rosa"), new("#FF2E3A48","Perla celeste"), new("#FF2E4040","Perla menta"), new("#FF3A3350","Perla lila"), new("#FF4A4338","Perla champán"),
                           new("#FF353A44","Perla grafito"), new("#FF2F3A55","Perla azul"), new("#FF45363E","Perla humo"), new("#FFE6E4F0","Perla blanca"), new("#FF202030","Perla negra") },
                new Sw[] { new("#FFF4C2E8","Rosa perla"), new("#FFBFE3FF","Celeste perla"), new("#FFC9F5E1","Menta perla"), new("#FFD9C8FF","Lila perla"), new("#FFF5E6C4","Champán"),
                           new("#FFE8EAF2","Blanco perla"), new("#FFFFD6E0","Rosa pálido"), new("#FFB8F0E8","Aguamarina"), new("#FFE0C3FC","Orquídea"), new("#FFDCE3F0","Plata") },
                new Sw[] { new("#FF2B2536","Rosa nocturno"), new("#FF232E3A","Celeste nocturno"), new("#FF233333","Menta nocturna"), new("#FF2B2842","Lila nocturno"), new("#FF38322A","Champán oscuro"),
                           new("#FF2A2E38","Grafito perlado"), new("#FF222B44","Azul nocturno"), new("#FF35292F","Humo rosado"), new("#FF3C3C4E","Plata oscura"), new("#FF181822","Perla negra") },
            },
        };

        private static Brush SwatchBrush(string hex)
            => TryParseBrush(hex, out var b) ? b : Brushes.Transparent;

        private void InitColorPalettes()
        {
            _s.CustomSwatchesBg     ??= new List<string>();
            _s.CustomSwatchesBorder ??= new List<string>();
            _s.CustomSwatchesTitle  ??= new List<string>();

            bool prev = _loading;
            _loading = true;
            CbNeonGlow.IsChecked = _s.ColorNeonGlow;
            CbPearlSheen.IsChecked = _s.ColorPearlSheen;
            SliderFinishStrength.Value = Math.Clamp(_s.ColorFinishStrength, 0, 100);
            TbFinishStrength.Text = $"{Math.Clamp(_s.ColorFinishStrength, 0, 100)}%";
            _loading = prev;

            RebuildPalettes();
            UpdateFinishUi();
            UpdatePalHint();
        }

        private void RebuildPalettes()
        {
            if (PalBg == null || PalBorder == null || PalTitle == null) return;
            FillPalette(PalBg,     0, PaletteBg_Click,     _s.CustomSwatchesBg,     TbBgColor);
            FillPalette(PalBorder, 1, PaletteBorder_Click, _s.CustomSwatchesBorder, TbBorderColor);
            FillPalette(PalTitle,  2, PaletteTitle_Click,  _s.CustomSwatchesTitle,  TbTitleColor);
            RefreshColorFieldStates();
        }

        // ── Estado de los campos de color ─────────────────────────────────────
        private static readonly Brush ColorRing    = FrozenBrush(0xE2, 0xE8, 0xF0);
        private static readonly Brush ColorInvalid = FrozenBrush(0xEF, 0x44, 0x44);
        private static readonly Brush ColorInvalidText = FrozenBrush(0xFC, 0xA5, 0xA5);

        private static Brush FrozenBrush(byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        /// <summary>
        /// Deja a la vista qué color está en uso: la muestra de la paleta que coincide con el valor actual lleva un aro claro,
        /// y un valor mal escrito en el campo se marca en rojo (en vez de ignorarse sin avisar).
        /// </summary>
        private void RefreshColorFieldStates()
        {
            if (TbBgColor == null || TbBorderColor == null || TbTitleColor == null ||
                PalBg == null || PalBorder == null || PalTitle == null) return;
            MarkColorField(TbBgColor,     PalBg,     ignoreAlpha: true);    // el fondo toma su alfa del deslizador de opacidad
            MarkColorField(TbBorderColor, PalBorder, ignoreAlpha: false);
            MarkColorField(TbTitleColor,  PalTitle,  ignoreAlpha: false);
        }

        private static void MarkColorField(TextBox field, WrapPanel palette, bool ignoreAlpha)
        {
            bool valid = TryParseColor(field.Text, out Color current);
            if (valid) { field.ClearValue(TextBox.ForegroundProperty); field.ClearValue(TextBox.BorderBrushProperty); }
            else { field.Foreground = ColorInvalidText; field.BorderBrush = ColorInvalid; }

            foreach (UIElement child in palette.Children)
            {
                if (child is not Border dot || dot.Tag is not string hex) continue;
                bool match = valid && TryParseColor(hex, out Color sw) &&
                             sw.R == current.R && sw.G == current.G && sw.B == current.B &&
                             (ignoreAlpha || sw.A == current.A);
                if (match) { dot.BorderBrush = ColorRing; dot.BorderThickness = new Thickness(2); }
                else { dot.ClearValue(Border.BorderBrushProperty); dot.ClearValue(Border.BorderThicknessProperty); }
            }
        }

        private void FillPalette(WrapPanel host, int slot, MouseButtonEventHandler click, List<string> mine, TextBox target)
        {
            host.Children.Clear();
            var dotStyle = host.TryFindResource("Dot") as Style;
            bool isMine = _palTab == "mine";

            IEnumerable<Sw> items = isMine
                ? mine.Select(h => new Sw(h, h))
                : StylePalettes[_palTab][slot];

            foreach (var sw in items)
            {
                var dot = new Border
                {
                    Style = dotStyle,
                    Background = SwatchBrush(sw.Hex),
                    Tag = sw.Hex,
                    ToolTip = isMine ? sw.Hex + "  ·  clic derecho para quitar" : sw.Name,
                };
                dot.MouseLeftButtonDown += click;
                if (isMine)
                {
                    string hx = sw.Hex;
                    dot.MouseRightButtonDown += (_, e) =>
                    {
                        mine.RemoveAll(m => string.Equals(m, hx, StringComparison.OrdinalIgnoreCase));
                        AutoSaveSettings();
                        RebuildPalettes();
                        e.Handled = true;
                    };
                }
                host.Children.Add(dot);
            }

            // Botón «+»: crea un color propio con el selector y lo guarda en «Míos».
            var plus = new Border
            {
                Style = dotStyle,
                Background = Brushes.Transparent,
                ToolTip = "Crear color propio",
                Child = new TextBlock
                {
                    Text = "+",
                    Foreground = new SolidColorBrush(Color.FromRgb(0x87, 0x96, 0xAE)),
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -2, 0, 0),
                },
            };
            plus.MouseLeftButtonDown += (_, _) => AddCustomSwatch(target, mine);
            host.Children.Add(plus);
        }

        private void AddCustomSwatch(TextBox target, List<string> mine)
        {
            TryParseColor(target.Text, out var initial);
            var dlg = new ColorPickerDialog(initial) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            string hex = ColorToHex(dlg.SelectedColor);
            mine.RemoveAll(m => string.Equals(m, hex, StringComparison.OrdinalIgnoreCase));
            mine.Insert(0, hex);
            if (mine.Count > MaxCustomSwatches) mine.RemoveRange(MaxCustomSwatches, mine.Count - MaxCustomSwatches);

            target.Text = hex;          // dispara el guardado y la aplicación en vivo, igual que el selector normal
            AutoSaveSettings();
            if (RbPalMine.IsChecked != true) RbPalMine.IsChecked = true;   // muestra «Míos» (reconstruye al activarse)
            else RebuildPalettes();
            UpdatePreviews();
        }

        private void ColorPalTab_Checked(object sender, RoutedEventArgs e)
        {
            if (PalBg == null || sender is not RadioButton rb || rb.Tag is not string key) return;
            _palTab = key;
            RebuildPalettes();
            UpdatePalHint();
        }

        private void UpdatePalHint()
        {
            if (TbPalHint == null) return;
            string text = _palTab switch
            {
                "neon"  when !_s.ColorNeonGlow   => "Lucen más con «Resplandor neón» activado, abajo.",
                "pearl" when !_s.ColorPearlSheen => "Lucen más con «Brillo perlado» activado, abajo.",
                _ => string.Empty,
            };
            TbPalHint.Text = text;
            TbPalHint.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ── Acabados ──────────────────────────────────────────────────────────
        private void CbColorFinish_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.ColorNeonGlow   = CbNeonGlow.IsChecked == true;
            _s.ColorPearlSheen = CbPearlSheen.IsChecked == true;
            UpdateFinishUi();
            UpdatePalHint();
            ApplyFinishToAllFences();
            AutoSaveSettings();
        }

        private void SliderFinishStrength_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbFinishStrength == null) return;
            int v = (int)Math.Round(SliderFinishStrength.Value);
            TbFinishStrength.Text = $"{v}%";
            if (v == _s.ColorFinishStrength) return;
            _s.ColorFinishStrength = v;
            ApplyFinishToAllFences();
            AutoSaveSettings();
        }

        private void UpdateFinishUi()
        {
            if (FinishStrengthRow == null) return;
            bool on = _s.ColorNeonGlow || _s.ColorPearlSheen;
            FinishStrengthRow.IsEnabled = on;
            FinishStrengthRow.Opacity = on ? 1.0 : 0.4;
        }

        private static void ApplyFinishToAllFences()
        {
            foreach (var fence in FenceManager.Instance.Fences)
                fence.ApplyColorFinish();
        }
    }
}
