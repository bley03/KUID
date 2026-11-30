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
        // ── Cableado de controles que el nuevo diseño no enlaza desde XAML ────
        private void WireLegacyHandlers()
        {
            TbGridCols.TextChanged += TbGridCols_TextChanged;
            TbGridCols.LostFocus   += TbGridCols_LostFocus;
            TbGridRows.TextChanged += TbGridRows_TextChanged;
            TbGridRows.LostFocus   += TbGridRows_LostFocus;
            TbAutoSaveInterval.LostFocus += TbAutoSaveInterval_LostFocus;
            TbAnimColor.LostFocus  += TbAnimColor_LostFocus;
            TbGamingProcesses.LostFocus += TbGamingLists_LostFocus;
            TbGamingIgnored.LostFocus   += TbGamingLists_LostFocus;
            CbInheritStyle.Click   += CbInheritStyle_Click;
            Closed += (_, _) => MemoryTrimmer.TrimSoon();
            InitPerfLiveRefresh();
        }

        // ── Handlers del nuevo diseño (con la lógica original de siempre) ─────
        private static readonly Dictionary<string, (string Bg, string Border, string Title)> ThemePresets = new()
        {
            ["dark"]   = ("#CC1E1E2E", "#FF5A5A7A", "#FF1A1A30"),
            ["blue"]   = ("#CC0D1B3E", "#FF5B9CF6", "#FF0F1F4A"),
            ["green"]  = ("#CC0D2B1E", "#FF4EC9A0", "#FF0F3020"),
            ["red"]    = ("#CC2B0D0D", "#FFF06060", "#FF3A0F0F"),
            ["purple"] = ("#CC1A0D2B", "#FFA855F7", "#FF200F38"),
            ["oled"]   = ("#E8060614", "#FF3A6090", "#FF080818"),
        };

        private void BtnTheme_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.Tag is not string tag) return;
            if (ThemePresets.TryGetValue(tag, out var t)) ApplyTheme(t.Bg, t.Border, t.Title);
        }

        private void AnimThemeCard_Click(object sender, RoutedEventArgs e)
        {
            if (_loading || sender is not FrameworkElement fe || fe.Tag is not string tag) return;
            SelectAnimTheme(tag);                      // solo el efecto; no toca los colores del usuario
            ApplyAnimationToAll(restart: true);
        }

        private void AnimColorDot_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_loading || sender is not FrameworkElement fe) return;
            string tag = fe.Tag?.ToString() ?? string.Empty;
            TbAnimColor.Text = tag.Equals("auto", StringComparison.OrdinalIgnoreCase)
                ? string.Empty : AnimationThemes.NormalizeColor(tag);
            ApplyAnimationToAll(restart: false);
        }

        private void BtnCustomAnimColor_Click(object sender, RoutedEventArgs e)
        {
            // El selector devuelve AARRGGBB (8 dígitos) y el color de animación es #RRGGBB: sin quitar el alfa
            // NormalizeColor lo descartaba y el panel volvía a «Auto».
            if (!TryParseColor(AnimationThemes.NormalizeColor(TbAnimColor.Text), out var initial))
                initial = Color.FromRgb(0xFB, 0x92, 0x3C);
            var dlg = new ColorPickerDialog(initial) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            Color c = dlg.SelectedColor;
            TbAnimColor.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            TbAuroraColors.Text = string.Empty;   // un color único sustituye a las capas
            ApplyAnimationToAll(restart: false);
        }

        private void UpdateAnimColorSwatch()
        {
            string hex = AnimationThemes.NormalizeColor(TbAnimColor.Text);
            bool custom = hex.Length > 0;
            if (TxtAnimColorLabel != null) TxtAnimColorLabel.Text = custom ? hex : "AUTO";
            if (BtnCustomAnimColor != null && custom && TryParseBrush(hex, out var b)) BtnCustomAnimColor.Tag = b;
        }

        private void PaletteBg_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => Palette_Click(sender, e);

        private void BtnApplyToAll_Click(object sender, RoutedEventArgs e)
        {
            ApplyToAllFences();
            ApplyAnimationToAll(restart: true);
            MessageBox.Show(
                $"Configuración aplicada a {FenceManager.Instance.Fences.Count} panel(es) activo(s).",
                "KUID", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void CbBehavior_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.PeekEnabled        = CbPeekEnabled.IsChecked      == true;
            _s.EnableSnapping     = CbEnableSnapping.IsChecked   == true;
            _s.SnapToScreenEdges  = CbSnapScreenEdges.IsChecked  == true;
            _s.SnapToScreenCenter = CbSnapScreenCenter.IsChecked == true;
            _s.ShowSnapGuides     = CbShowSnapGuides.IsChecked   == true;
            _s.EnableGrid         = CbEnableGrid.IsChecked       == true;
            AutoSaveSettings();
        }

        private void CbSystem_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            bool autoSaveChanged = _s.AutoSave != (CbAutoSave.IsChecked == true);
            _s.StartWithWindows = CbStartWithWindows.IsChecked == true;
            _s.AutoSave         = CbAutoSave.IsChecked == true;
            FenceManager.Instance.SaveSettings();        // escribe el registro de inicio al momento
            if (autoSaveChanged) FenceManager.Instance.RestartAutoSave();
        }

        private void CbGaming_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.AutoGamingMode         = CbAutoGaming.IsChecked == true;
            _s.GamingDetectFullscreen = CbGamingFullscreen.IsChecked == true;
            ApplyPerformanceChange();
        }

        private void RbPerf_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading || sender is not RadioButton rb || rb.IsChecked != true) return;
            _s.PerformanceProfile =
                rb == RbPerfGaming ? PerformanceProfile.Gaming
                : rb == RbPerfSaver ? PerformanceProfile.PowerSaver
                : PerformanceProfile.Balanced;
            ApplyPerformanceChange();
        }

        private void RbLabelStyle_Checked(object sender, RoutedEventArgs e) { /* opción aún sin soporte en los paneles */ }

        private void CbAutoOrganize_Click(object sender, RoutedEventArgs e) => CbEnableAutoOrganize_Click(sender, e);

        private void BtnRefreshMods_Click(object sender, RoutedEventArgs e) => RefreshModsList();

        private void BtnCopyPath_Click(object sender, RoutedEventArgs e)
        {
            try { Clipboard.SetText(TbStoragePath.Text); }
            catch (Exception ex) { Logger.Debug("No se pudo copiar la ruta al portapapeles", ex); }
        }

        private void BtnBackup_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                FenceManager.Instance.SaveLayoutNow();
                StorageService.CreateBackup(force: true);
                MessageBox.Show("Copia de seguridad creada.", "KUID", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo crear la copia de seguridad.", ex);
                MessageBox.Show("No se pudo crear la copia de seguridad.", "KUID", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // Restaurar se hace a mano desde la carpeta de copias (copiar sobre layout.json con KUID cerrado):
        // sobrescribirlo con la app abierta lo pisaría al guardar.
        private void BtnRestoreBackup_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.IO.Directory.CreateDirectory(StorageService.BackupFolder);
                Process.Start(new ProcessStartInfo("explorer.exe", StorageService.BackupFolder) { UseShellExecute = true });
            }
            catch (Exception ex) { Logger.Warn("No se pudo abrir la carpeta de copias.", ex); }
        }


        // ── Marcado de las tarjetas seleccionadas (tema rápido y tema animado) ─────
        private static readonly SolidColorBrush CardSelBrush  = Freeze(new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)));
        private static readonly SolidColorBrush CardIdleBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x1A, 0x28, 0x3F)));
        private static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }
        private List<Button>? _themeCards, _animCards;

        private static void CollectButtons(DependencyObject root, List<Button> into)
        {
            foreach (object o in LogicalTreeHelper.GetChildren(root))
            {
                if (o is Button b && b.Tag is string) into.Add(b);
                if (o is DependencyObject d) CollectButtons(d, into);
            }
        }

        private static T? FindVisual<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var ch = VisualTreeHelper.GetChild(root, i);
                if (ch is T t) return t;
                var r = FindVisual<T>(ch);
                if (r != null) return r;
            }
            return null;
        }

        private static string Rgb6(string? hex)
        {
            string h = (hex ?? "").Trim().TrimStart('#').ToUpperInvariant();
            return h.Length >= 6 ? h.Substring(h.Length - 6) : h;
        }

        private static void SetCardSelected(Button b, bool selected)
        {
            b.BorderBrush = selected ? CardSelBrush : CardIdleBrush;
            b.BorderThickness = new Thickness(selected ? 1.5 : 1);
            b.ApplyTemplate();
            var dot = FindVisual<Ellipse>(b);
            if (dot != null) dot.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
        }

        private static bool SameAnimTheme(string cardTag, string current)
        {
            if (string.Equals(cardTag, current, StringComparison.Ordinal)) return true;
            if (cardTag == "none" || current == "none") return false;
            return FxLegacyThemeMigration.TryGetRecipeId(cardTag, out string a) &&
                   FxLegacyThemeMigration.TryGetRecipeId(current, out string b) &&
                   string.Equals(a, b, StringComparison.Ordinal);
        }

        private void UpdateCardSelection()
        {
            if (_themeCards == null)
            {
                var all = new List<Button>();
                CollectButtons(PageAppearance, all);
                CollectButtons(PageEffects, all);
                _themeCards = all.Where(b => ThemePresets.ContainsKey((string)b.Tag)).ToList();
                _animCards  = all.Where(b => ((string)b.Tag) == "none" || ((string)b.Tag).StartsWith("fx-", StringComparison.Ordinal) || ((string)b.Tag).StartsWith("fxr-", StringComparison.Ordinal)).ToList();
            }

            // Tema rápido: se marca solo si los 3 colores actuales coinciden con el preset (la opacidad no cuenta).
            string? current = null;
            foreach (var kv in ThemePresets)
                if (Rgb6(TbBgColor.Text) == Rgb6(kv.Value.Bg) && Rgb6(TbBorderColor.Text) == Rgb6(kv.Value.Border)
                    && Rgb6(TbTitleColor.Text) == Rgb6(kv.Value.Title)) { current = kv.Key; break; }
            foreach (var b in _themeCards) SetCardSelected(b, (string)b.Tag == current);

            // Tema animado: el que tenga el combo de efecto.
            string anim = (CbAnimTheme.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "none";
            foreach (var b in _animCards) SetCardSelected(b, SameAnimTheme((string)b.Tag, anim));
            UpdateHero();
        }

        // ── Buscador (Ctrl+K): salta a la sección que coincide ─────────────────
        private const string SearchPlaceholder = "Buscar ajuste...";
        private static readonly SolidColorBrush SearchDim  = new(Color.FromRgb(0x44, 0x55, 0x66));
        private static readonly SolidColorBrush SearchText = new(Color.FromRgb(0xC8, 0xDE, 0xFF));

        private void InitializeSearch()
        {
            if (TbSearch == null) return;
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.K &&
                    (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
                {
                    // Con la página Tienda abierta, Ctrl+K busca efectos en vez de saltar entre secciones.
                    if (StoreHost.Content is StorePanel store && store.IsVisible)
                    {
                        store.FocusSearch();
                        e.Handled = true;
                        return;
                    }
                    TbSearch.Focus();
                    TbSearch.SelectAll();
                    e.Handled = true;
                }
            };
            TbSearch.GotFocus += (s, e) =>
            {
                if (TbSearch.Text == SearchPlaceholder) TbSearch.Text = "";
                TbSearch.Foreground = SearchText;
            };
            TbSearch.LostFocus += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(TbSearch.Text))
                {
                    TbSearch.Text = SearchPlaceholder;
                    TbSearch.Foreground = SearchDim;
                }
            };
            TbSearch.KeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape) { TbSearch.Text = ""; Keyboard_ClearFocus(); }
            };
            TbSearch.TextChanged += (s, e) => JumpToSearchMatch(TbSearch.Text);
        }

        private void Keyboard_ClearFocus() => System.Windows.Input.FocusManager.SetFocusedElement(this, null);

        private static string Fold(string s) =>
            new string(s.Normalize(System.Text.NormalizationForm.FormD)
                .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                .ToArray()).ToLowerInvariant();

        // Palabras clave extra de cada página (sinónimos que no aparecen en sus textos, p. ej. «imán» para el snap).
        private static readonly (string Nav, string Aliases)[] SearchAliases =
        {
            ("NavHome",        "inicio tareas ayuda guia empezar"),
            ("NavAppearance",  "apariencia tema temas colores color fondo borde titulo tinte transparencia opacidad aplicar todos propagar estilo"),
            ("NavEffects",     "efectos animado animados particulas animacion velocidad densidad brillo viento lluvia nieve aurora luz borde fx studio tienda instalar gratis catalogo comprar descargar nuevos"),
            ("NavIcons",       "iconos tamano etiquetas nombres ocultar alinear alineacion centro izquierda derecha animacion hover raton globo ruta tooltip abrir"),
            ("NavFrame",       "marco borde bordes esquinas redondeo barra titulo texto fuente acento botones candado anclar colapsar skin imagen png decoracion galeria"),
            ("NavBehavior",    "comportamiento modo estatico autoroll colapsado snap iman imantar guias cuadricula grid reposo fantasma invisible oled barra limpia"),
            ("NavPeek",        "peek atajo tecla teclado hotkey combinacion alternar mostrar paneles"),
            ("NavOrganize",    "organizacion organizar auto reglas clasificacion escritorio"),
            ("NavSystem",      "general sistema inicio windows arranque pantalla carga splash guia actualizaciones guardado automatico instantaneas"),
            ("NavPerformance", "rendimiento perfil equilibrado ahorro bateria portatil gaming juego juegos recursos fps fluidez pantalla completa animaciones pausar gpu"),
            ("NavStorage",     "almacenamiento datos rutas copias respaldo backup"),
            ("NavMods",        "mods extensiones shaders complementos kuid"),
        };

        private List<(RadioButton Nav, string[] Words, string Full)>? _searchIndex;

        /// <summary>Texto visible de una página (títulos, etiquetas, casillas, botones, opciones y cabeceras de secciones plegables).</summary>
        private static string CollectPageText(DependencyObject root)
        {
            var sb = new System.Text.StringBuilder();
            void Walk(DependencyObject d)
            {
                switch (d)
                {
                    case TextBlock tb: sb.Append(tb.Text).Append(' '); break;
                    case Expander ex when ex.Header is string h: sb.Append(h).Append(' '); break;
                    case ContentControl cc when cc.Content is string s: sb.Append(s).Append(' '); break;
                }
                foreach (var child in LogicalTreeHelper.GetChildren(d))
                    if (child is DependencyObject dc) Walk(dc);
            }
            Walk(root);
            return sb.ToString();
        }

        /// <summary>Índice de búsqueda: sinónimos + el texto real de cada página, así lo que se busca coincide con lo que se ve
        /// (y los ajustes que se muevan de página en el futuro siguen apareciendo en su sitio).</summary>
        private List<(RadioButton Nav, string[] Words, string Full)> BuildSearchIndex()
        {
            var index = new List<(RadioButton, string[], string)>();
            foreach (var (nav, page) in NavPages())
            {
                if (nav.Visibility != Visibility.Visible) continue;   // p. ej. Mods mientras esté apagado
                string aliases = SearchAliases.FirstOrDefault(a => a.Nav == nav.Name).Aliases ?? "";
                string full = Fold(aliases + " " + CollectPageText(page));
                index.Add((nav, full.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries), full));
            }
            return index;
        }

        private void JumpToSearchMatch(string query)
        {
            if (string.IsNullOrWhiteSpace(query) || query == SearchPlaceholder) return;
            string[] qWords = Fold(query.Trim()).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (qWords.Length == 0) return;

            _searchIndex ??= BuildSearchIndex();

            // La primera página (en el orden del menú) donde coinciden TODAS las palabras buscadas.
            foreach (var (nav, words, full) in _searchIndex)
            {
                bool all = qWords.All(q =>
                    words.Any(w => w.StartsWith(q, StringComparison.Ordinal)) ||
                    (q.Length >= 3 && full.Contains(q, StringComparison.Ordinal)));
                if (all) { nav.IsChecked = true; return; }
            }
        }

        // ── Restaurar valores por defecto ────────────────────────────────────
        private void BtnRestore_Click(object sender, RoutedEventArgs e)
        {
            var ask = MessageBox.Show(this,
                "¿Restaurar la configuración global a sus valores por defecto?\n\nTus paneles y accesos directos no se tocan.",
                "Restaurar valores", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ask != MessageBoxResult.Yes) return;

            bool was = _loading;
            _loading = true;
            try
            {
                // No se restauran: actualizaciones, perfil de rendimiento ni las listas de juegos del usuario.
                var keep = new HashSet<string>
                {
                    nameof(AppSettings.AutoCheckUpdates), nameof(AppSettings.UpdateChannel),
                    nameof(AppSettings.LastUpdateCheckUtc), nameof(AppSettings.PerformanceProfile),
                    nameof(AppSettings.AutoGamingMode), nameof(AppSettings.GamingDetectFullscreen),
                    nameof(AppSettings.GamingProcesses), nameof(AppSettings.GamingIgnoredProcesses)
                };
                var defaults = new AppSettings();
                foreach (var p in typeof(AppSettings).GetProperties())
                {
                    if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length != 0) continue;
                    if (keep.Contains(p.Name)) continue;
                    p.SetValue(_s, p.GetValue(defaults));
                }

                FenceManager.Instance.RestartAutoSave();
                FenceManager.Instance.SaveSettings();

                LoadSettings();
                LoadPerformanceSettings();
                RefreshHomeQuick();
                LoadLookControls();
                LoadSkinControls();
                UpdatePreviews();
            }
            catch (Exception ex) { Logger.Warn("No se pudo restaurar la configuración.", ex); }
            finally { _loading = was; }
        }
    }
}
