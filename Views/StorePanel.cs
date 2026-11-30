using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using KUID.Services;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using KUID.Views.FxRenderer;

namespace KUID.Views
{
    /// <summary>
    /// Tienda de efectos (gratuita por ahora), pensada para vivir dentro de la página «Tienda» de la configuración.
    /// Cabecera con contador de instalados, buscador (Ctrl+K) y chips de categoría; a la izquierda el catálogo con muestra de
    /// color, estado y borde reactivo al color del efecto; a la derecha un visor grande e interactivo (el cursor y el clic
    /// llegan al efecto) con modo de prueba con iconos, descripción y botón Instalar gratis → Instalado.
    /// Instalar lo registra en el estado de la tienda (<see cref="StoreState"/>); no usa la carpeta Mods. Construida en código.
    /// </summary>
    public sealed class StorePanel : UserControl
    {
        // Paleta de la interfaz: oscuro elegante con acentos morados/neón.
        private static readonly Color Accent = Color.FromRgb(0xA8, 0x55, 0xF7);
        private static readonly Color AccentSoft = Color.FromRgb(0xC4, 0xA7, 0xFF);
        private static readonly Color PanelColor = Color.FromRgb(0x0D, 0x0F, 0x1C);
        private static readonly Color Card = Color.FromRgb(0x0A, 0x0C, 0x16);
        private static readonly Color Line = Color.FromRgb(0x1E, 0x22, 0x3A);

        private static readonly Dictionary<string, string> InteractionHint = new(StringComparer.Ordinal)
        {
            ["tormenta"] = "👆 Clic: dispara un rayo extra",
            ["hojas_otono"] = "🖱 Cursor: las hojas se apartan",
            ["latido"] = "👆 Clic: acelera el pulso",
            ["escarcha"] = "🖱 Cursor: aparta los cristales",
            ["fuegos_artificiales"] = "👆 Clic: explosión donde pulses",
            ["burbujas_menta"] = "👆 Clic: revienta las burbujas",
        };

        private readonly Dictionary<string, Border> _cards = new();
        private readonly Dictionary<string, (Border Pill, TextBlock Text)> _pills = new();
        private readonly Dictionary<string, string> _searchText = new();
        private readonly Dictionary<string, Border> _chips = new();
        private readonly Grid _previewHost = new();
        private readonly FxRenderVisual _previewVisual = new() { IsHitTestVisible = false, ClipToBounds = true };
        private readonly UniformGrid _iconsOverlay = new() { Columns = 4, Rows = 2, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        private readonly Border _previewBorder = new();
        private readonly FxRuntimeHostService? _host;
        private readonly StackPanel _list = new() { Margin = new Thickness(2, 0, 8, 0) };
        private readonly TextBlock _tbCount = new();
        private readonly TextBlock _tbListTitle = new();
        private readonly TextBlock _tbEmpty = new();
        private readonly TextBox _search = new();
        private readonly TextBlock _searchPlaceholder = new();
        private readonly TextBlock _tbName = new();
        private readonly TextBlock _tbDesc = new();
        private readonly TextBlock _tbHint = new();
        private readonly TextBlock _tbStatus = new();
        private readonly TextBlock _tbCategory = new();
        private readonly TextBlock _tbInteraction = new();
        private readonly Border _interactionTag = new();
        private readonly Border _btnAction = new();
        private readonly TextBlock _btnActionText = new();
        private readonly Border _btnRemove = new();
        private readonly Border _btnIcons = new();
        private readonly TextBlock _btnIconsText = new();
        private readonly Border _namePill = new();
        private readonly TextBlock _namePillText = new();
        private FxInstanceId? _previewInstance;
        private StoreItem? _selected;
        private string? _filter;          // null = Todos
        private bool _iconsTest;
        private bool _recipeBehindIcons;

        public StorePanel()
        {
            // La página de configuración se desplaza en vertical, así que el panel necesita una altura propia.
            Height = 580;
            FontFamily = new FontFamily("Segoe UI");
            _host = (Application.Current as App)?.FxRuntimeHost;

            BuildUI();
            Loaded += (_, _) => { if (!_previewInstance.HasValue && _selected != null) StartPreview(_selected); else SynchronizePreview(); };
            Unloaded += (_, _) => StopPreview();
            IsVisibleChanged += (_, _) => SynchronizePreview();
            _previewHost.SizeChanged += (_, _) => SynchronizePreview();
            _previewHost.Background = Brushes.Transparent;
            _previewHost.PreviewMouseMove += (_, e) => ForwardPreviewPointer(e, e.LeftButton == MouseButtonState.Pressed);
            _previewHost.PreviewMouseLeftButtonDown += (_, e) => ForwardPreviewPointer(e, pressed: true);
            _previewHost.PreviewMouseLeftButtonUp += (_, e) => ForwardPreviewPointer(e, pressed: false);
            _previewHost.MouseLeave += (_, _) =>
            {
                if (_host != null && !_host.IsDisposed && _previewInstance.HasValue)
                    _host.SetPointer(_previewInstance.Value, 0, 0, inside: false);
            };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { FocusSearch(); e.Handled = true; }
            };

            if (StoreCatalog.AllItems.Count > 0) Select(StoreCatalog.AllItems[0]);
            RefreshChips();
        }

        /// <summary>Lleva el foco al buscador (Ctrl+K).</summary>
        public void FocusSearch()
        {
            _search.Focus();
            _search.SelectAll();
        }

        // ── Construcción de la interfaz ────────────────────────────────────────
        private void BuildUI()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            UIElement header = BuildHeader();
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var body = new Grid { Margin = new Thickness(14, 0, 14, 14) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            UIElement left = BuildCatalogColumn();
            Grid.SetColumn(left, 0);
            body.Children.Add(left);
            UIElement right = BuildDetailColumn();
            Grid.SetColumn(right, 1);
            body.Children.Add(right);
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            var background = new LinearGradientBrush(Color.FromRgb(0x10, 0x10, 0x22), PanelColor, 90);
            background.Freeze();
            Content = new Border
            {
                Background = background,
                BorderBrush = Solid(Line),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Child = root
            };
        }

        private UIElement BuildHeader()
        {
            var top = new Grid { Margin = new Thickness(16, 14, 16, 10) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });

            var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(new TextBlock
            {
                Text = "✦", Foreground = Solid(Accent), FontSize = 17, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center
            });
            title.Children.Add(new TextBlock
            {
                Text = "Tienda de efectos", Foreground = Brushes.White, FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(title, 0);
            top.Children.Add(title);

            _tbCount.Foreground = Solid(AccentSoft);
            _tbCount.FontSize = 11;
            _tbCount.FontWeight = FontWeights.SemiBold;
            var countPill = new Border
            {
                Background = Solid(Accent.R, Accent.G, Accent.B, 40),
                BorderBrush = Solid(Accent.R, Accent.G, Accent.B, 110),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(12, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Child = _tbCount
            };
            Grid.SetColumn(countPill, 1);
            top.Children.Add(countPill);

            UIElement searchBox = BuildSearchBox();
            Grid.SetColumn(searchBox, 2);
            top.Children.Add(searchBox);

            var chips = new WrapPanel { Margin = new Thickness(16, 0, 16, 12) };
            chips.Children.Add(BuildChip(null, "Todos"));
            foreach (string category in StoreCatalog.Categories) chips.Children.Add(BuildChip(category, category));

            var stack = new StackPanel();
            stack.Children.Add(top);
            stack.Children.Add(chips);
            return stack;
        }

        private UIElement BuildSearchBox()
        {
            _search.Background = Brushes.Transparent;
            _search.BorderThickness = new Thickness(0);
            _search.Foreground = Brushes.White;
            _search.CaretBrush = Solid(AccentSoft);
            _search.FontSize = 12;
            _search.VerticalContentAlignment = VerticalAlignment.Center;
            _search.Padding = new Thickness(0);
            _search.TextChanged += (_, _) =>
            {
                _searchPlaceholder.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                ApplyFilter();
            };
            _search.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { _search.Text = string.Empty; Keyboard.ClearFocus(); e.Handled = true; }
                else if (e.Key == Key.Enter)
                {
                    StoreItem? first = StoreCatalog.AllItems.FirstOrDefault(i => _cards[i.Id].Visibility == Visibility.Visible);
                    if (first != null) Select(first);
                    e.Handled = true;
                }
            };

            _searchPlaceholder.Text = "Buscar efecto…";
            _searchPlaceholder.Foreground = Solid(0x64, 0x6B, 0x8A);
            _searchPlaceholder.FontSize = 12;
            _searchPlaceholder.IsHitTestVisible = false;
            _searchPlaceholder.VerticalAlignment = VerticalAlignment.Center;

            var keyTag = new Border
            {
                Background = Solid(0x1A, 0x1D, 0x33),
                BorderBrush = Solid(Line),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 1, 5, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "Ctrl+K", Foreground = Solid(0x8A, 0x91, 0xB4), FontSize = 9, FontWeight = FontWeights.Bold }
            };

            var inner = new Grid();
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = new TextBlock { Text = "⌕", Foreground = Solid(0x8A, 0x91, 0xB4), FontSize = 15, Margin = new Thickness(0, -2, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(icon, 0);
            var field = new Grid();
            field.Children.Add(_search);
            field.Children.Add(_searchPlaceholder);
            Grid.SetColumn(field, 1);
            Grid.SetColumn(keyTag, 2);
            inner.Children.Add(icon);
            inner.Children.Add(field);
            inner.Children.Add(keyTag);

            var box = new Border
            {
                Background = Solid(Card),
                BorderBrush = Solid(Line),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 7, 8, 7),
                Child = inner
            };
            _search.GotKeyboardFocus += (_, _) => box.BorderBrush = Solid(Accent);
            _search.LostKeyboardFocus += (_, _) => box.BorderBrush = Solid(Line);
            return box;
        }

        private Border BuildChip(string? category, string label)
        {
            var text = new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeights.SemiBold };
            var chip = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 0, 6, 4),
                Cursor = Cursors.Hand,
                Child = text,
                Tag = category
            };
            chip.MouseLeftButtonUp += (_, _) => { _filter = category; RefreshChips(); ApplyFilter(); };
            _chips[category ?? string.Empty] = chip;
            return chip;
        }

        private void RefreshChips()
        {
            foreach (var pair in _chips)
            {
                string? category = pair.Key.Length == 0 ? null : pair.Key;
                bool active = category == _filter;
                int count = StoreCatalog.AllItems.Count(item => StoreCatalog.MatchesCategory(item, category));
                var chip = pair.Value;
                var text = (TextBlock)chip.Child;
                text.Text = (category ?? "Todos") + "  " + count;
                text.Foreground = active ? Brushes.White : Solid(0x9A, 0xA0, 0xC0);
                chip.Background = active ? Solid(Accent.R, Accent.G, Accent.B, 70) : Solid(Card);
                chip.BorderBrush = active ? Solid(Accent) : Solid(Line);
            }
        }

        private UIElement BuildCatalogColumn()
        {
            _tbListTitle.Foreground = Solid(AccentSoft);
            _tbListTitle.FontSize = 9.5;
            _tbListTitle.FontWeight = FontWeights.Bold;
            _tbListTitle.Margin = new Thickness(4, 0, 0, 8);

            _tbEmpty.Text = "Ningún efecto coincide con la búsqueda.";
            _tbEmpty.Foreground = Solid(0x8A, 0x91, 0xB4);
            _tbEmpty.FontSize = 11.5;
            _tbEmpty.TextWrapping = TextWrapping.Wrap;
            _tbEmpty.Margin = new Thickness(6, 10, 6, 0);
            _tbEmpty.Visibility = Visibility.Collapsed;

            _list.Children.Add(_tbListTitle);
            foreach (StoreItem item in StoreCatalog.AllItems) _list.Children.Add(BuildCard(item));
            _list.Children.Add(_tbEmpty);

            return new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _list
            };
        }

        private Border BuildCard(StoreItem item)
        {
            Color color = ParseColor(item.Color);

            // Muestra de color: halo suave con un núcleo sólido, como una pequeña luz del efecto.
            var halo = new RadialGradientBrush();
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(230, color.R, color.G, color.B), 0.0));
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(110, color.R, color.G, color.B), 0.55));
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1.0));
            var swatch = new Grid { Width = 32, Height = 32, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            swatch.Children.Add(new Border { Background = halo, CornerRadius = new CornerRadius(16) });
            swatch.Children.Add(new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Mix(color, Colors.White, 0.35)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            });

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = item.Name, Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold });
            texts.Children.Add(new TextBlock
            {
                Text = StoreCatalog.CategoryOf(item) + (StoreCatalog.IsInteractive(item) ? "  ·  ✦ interactivo" : string.Empty),
                Foreground = Solid(0x7A, 0x82, 0xA6), FontSize = 9.5, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis
            });

            var pillText = new TextBlock { FontSize = 9.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            var pill = new Border
            {
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(7, 2, 7, 2),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), Child = pillText
            };
            _pills[item.Id] = (pill, pillText);

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(swatch, 0);
            Grid.SetColumn(texts, 1);
            Grid.SetColumn(pill, 2);
            row.Children.Add(swatch);
            row.Children.Add(texts);
            row.Children.Add(pill);

            var card = new Border
            {
                Background = Solid(Card),
                BorderBrush = Solid(Line),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(2, 0, 0, 6),
                Cursor = Cursors.Hand,
                Child = row
            };
            card.MouseEnter += (_, _) => { if (_selected?.Id != item.Id) card.Background = Solid(0x11, 0x14, 0x24); };
            card.MouseLeave += (_, _) => { if (_selected?.Id != item.Id) card.Background = Solid(Card); };
            card.MouseLeftButtonUp += (_, _) => Select(item);
            _cards[item.Id] = card;
            _searchText[item.Id] = Fold(item.Name + " " + item.Description + " " + StoreCatalog.CategoryOf(item) + " " +
                                        item.Id.Replace('_', ' ') + (StoreCatalog.IsInteractive(item) ? " interactivo clic cursor" : string.Empty));
            return card;
        }

        private UIElement BuildDetailColumn()
        {
            var column = new Grid { Margin = new Thickness(6, 0, 0, 0) };
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Visor: efecto en vivo (y, opcionalmente, iconos de prueba) con etiquetas flotantes.
            BuildIconsOverlay();
            _previewHost.Children.Add(_previewVisual);
            _previewHost.Children.Add(_iconsOverlay);
            Panel.SetZIndex(_iconsOverlay, 1);

            _tbCategory.Foreground = Brushes.White;
            _tbCategory.FontSize = 10;
            _tbCategory.FontWeight = FontWeights.SemiBold;
            var categoryTag = FloatingTag(_tbCategory);
            categoryTag.HorizontalAlignment = HorizontalAlignment.Left;
            categoryTag.VerticalAlignment = VerticalAlignment.Top;

            _tbInteraction.Foreground = Brushes.White;
            _tbInteraction.FontSize = 10;
            _tbInteraction.FontWeight = FontWeights.SemiBold;
            _interactionTag.Child = _tbInteraction;
            _interactionTag.Background = Solid(0x00, 0x00, 0x00, 130);
            _interactionTag.CornerRadius = new CornerRadius(8);
            _interactionTag.Padding = new Thickness(8, 3, 8, 3);
            _interactionTag.Margin = new Thickness(10);
            _interactionTag.HorizontalAlignment = HorizontalAlignment.Left;
            _interactionTag.VerticalAlignment = VerticalAlignment.Bottom;
            _interactionTag.IsHitTestVisible = false;

            _btnIconsText.FontSize = 10.5;
            _btnIconsText.FontWeight = FontWeights.SemiBold;
            _btnIcons.Child = _btnIconsText;
            _btnIcons.CornerRadius = new CornerRadius(8);
            _btnIcons.Padding = new Thickness(10, 4, 10, 4);
            _btnIcons.Margin = new Thickness(10);
            _btnIcons.HorizontalAlignment = HorizontalAlignment.Right;
            _btnIcons.VerticalAlignment = VerticalAlignment.Top;
            _btnIcons.Cursor = Cursors.Hand;
            _btnIcons.MouseLeftButtonUp += (_, _) => { _iconsTest = !_iconsTest; ApplyIconsTest(); };

            var previewContent = new Grid();
            previewContent.Children.Add(_previewHost);
            previewContent.Children.Add(categoryTag);
            previewContent.Children.Add(_interactionTag);
            previewContent.Children.Add(_btnIcons);

            _previewBorder.BorderThickness = new Thickness(1);
            _previewBorder.CornerRadius = new CornerRadius(12);
            _previewBorder.ClipToBounds = true;
            _previewBorder.Child = previewContent;
            Grid.SetRow(_previewBorder, 0);
            column.Children.Add(_previewBorder);

            _tbName.Foreground = Brushes.White;
            _tbName.FontSize = 18;
            _tbName.FontWeight = FontWeights.SemiBold;
            _tbName.VerticalAlignment = VerticalAlignment.Center;

            var pillText = _namePillText;
            pillText.FontSize = 10;
            pillText.FontWeight = FontWeights.Bold;
            _namePill.Child = pillText;
            _namePill.CornerRadius = new CornerRadius(8);
            _namePill.BorderThickness = new Thickness(1);
            _namePill.Padding = new Thickness(8, 2, 8, 2);
            _namePill.Margin = new Thickness(10, 0, 0, 0);
            _namePill.VerticalAlignment = VerticalAlignment.Center;

            var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
            nameRow.Children.Add(_tbName);
            nameRow.Children.Add(_namePill);

            _tbDesc.Foreground = Solid(0xCB, 0xD0, 0xE6);
            _tbDesc.FontSize = 12;
            _tbDesc.TextWrapping = TextWrapping.Wrap;
            _tbDesc.Margin = new Thickness(0, 5, 0, 0);

            _tbHint.Foreground = Solid(0x7A, 0x82, 0xA6);
            _tbHint.FontSize = 10.5;
            _tbHint.TextWrapping = TextWrapping.Wrap;
            _tbHint.Margin = new Thickness(0, 6, 0, 0);

            _btnActionText.Foreground = Brushes.White;
            _btnActionText.FontSize = 12.5;
            _btnActionText.FontWeight = FontWeights.SemiBold;
            _btnActionText.HorizontalAlignment = HorizontalAlignment.Center;
            _btnAction.Child = _btnActionText;
            _btnAction.CornerRadius = new CornerRadius(9);
            _btnAction.BorderThickness = new Thickness(1);
            _btnAction.Padding = new Thickness(26, 9, 26, 9);
            _btnAction.Cursor = Cursors.Hand;
            _btnAction.MouseLeftButtonUp += Action_Click;

            var removeText = new TextBlock { Text = "Quitar", Foreground = Solid(0xFC, 0xA5, 0xA5), FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            _btnRemove.Child = removeText;
            _btnRemove.CornerRadius = new CornerRadius(9);
            _btnRemove.BorderThickness = new Thickness(1);
            _btnRemove.BorderBrush = Solid(0x5B, 0x2A, 0x36);
            _btnRemove.Background = Solid(0x2A, 0x14, 0x1C);
            _btnRemove.Padding = new Thickness(14, 9, 14, 9);
            _btnRemove.Margin = new Thickness(8, 0, 0, 0);
            _btnRemove.Cursor = Cursors.Hand;
            _btnRemove.MouseLeftButtonUp += Remove_Click;

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            buttons.Children.Add(_btnAction);
            buttons.Children.Add(_btnRemove);

            _tbStatus.FontSize = 11;
            _tbStatus.TextWrapping = TextWrapping.Wrap;
            _tbStatus.Margin = new Thickness(0, 6, 0, 0);

            var info = new StackPanel { Margin = new Thickness(2, 12, 2, 0) };
            info.Children.Add(nameRow);
            info.Children.Add(_tbDesc);
            info.Children.Add(_tbHint);
            info.Children.Add(buttons);
            info.Children.Add(_tbStatus);
            Grid.SetRow(info, 1);
            column.Children.Add(info);
            return column;
        }

        private static Border FloatingTag(TextBlock text) => new()
        {
            Background = Solid(0x00, 0x00, 0x00, 130),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(10),
            IsHitTestVisible = false,
            Child = text
        };

        /// <summary>Iconos de escritorio de mentira para comprobar que el efecto no estorba a la lectura.</summary>
        private void BuildIconsOverlay()
        {
            _iconsOverlay.Margin = new Thickness(36, 44, 36, 36);
            _iconsOverlay.HorizontalAlignment = HorizontalAlignment.Center;
            _iconsOverlay.VerticalAlignment = VerticalAlignment.Center;
            _iconsOverlay.MaxWidth = 420;
            var tiles = new (string Glyph, string Label, Color Tint)[]
            {
                ("📁", "Documentos", Color.FromRgb(0x3B, 0x82, 0xF6)), ("🎮", "Juegos", Color.FromRgb(0xA8, 0x55, 0xF7)),
                ("🖼", "Imágenes", Color.FromRgb(0x10, 0xB9, 0x81)), ("🎵", "Música", Color.FromRgb(0xF4, 0x72, 0xB6)),
                ("🌐", "Navegador", Color.FromRgb(0x06, 0xB6, 0xD4)), ("⚙", "Ajustes", Color.FromRgb(0x94, 0xA3, 0xB8)),
                ("📝", "Notas", Color.FromRgb(0xF5, 0x9E, 0x0B)), ("🗂", "Proyectos", Color.FromRgb(0xEF, 0x44, 0x44)),
            };
            foreach (var (glyph, label, tint) in tiles)
            {
                var tile = new Border
                {
                    Width = 40, Height = 40, CornerRadius = new CornerRadius(10),
                    Background = new SolidColorBrush(Color.FromArgb(70, tint.R, tint.G, tint.B)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(120, tint.R, tint.G, tint.B)),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = glyph, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 19, Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                    }
                };
                var item = new StackPanel { Margin = new Thickness(0, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Center };
                item.Children.Add(tile);
                item.Children.Add(new TextBlock
                {
                    Text = label, Foreground = Brushes.White, FontSize = 10, Margin = new Thickness(0, 4, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                _iconsOverlay.Children.Add(item);
            }
        }

        // ── Lógica ─────────────────────────────────────────────────────────────
        private void Select(StoreItem item)
        {
            _selected = item;
            _tbName.Text = item.Name;
            _tbDesc.Text = item.Description;
            _tbHint.Text = "Al instalarlo aparece en Tema y Colores → Temas animados. Si lo quitas, vuelve aquí.";
            _tbCategory.Text = StoreCatalog.CategoryOf(item);
            bool hasHint = InteractionHint.TryGetValue(item.Id, out string? hint);
            _tbInteraction.Text = hint ?? string.Empty;
            _interactionTag.Visibility = hasHint ? Visibility.Visible : Visibility.Collapsed;
            SetStatus(string.Empty, false);
            StartPreview(item);
            ApplyAccent(item);
            RefreshSelectionUi();
            ApplyIconsTest();
        }

        /// <summary>El visor y la tarjeta adoptan el color del efecto: fondo teñido, borde y resplandor reactivos.</summary>
        private void ApplyAccent(StoreItem item)
        {
            Color color = ParseColor(item.Color);
            var background = new LinearGradientBrush(Mix(color, Color.FromRgb(0x05, 0x06, 0x0E), 0.90), Color.FromRgb(0x06, 0x07, 0x12), 90);
            background.Freeze();
            _previewBorder.Background = background;
            _previewBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(150, color.R, color.G, color.B));
            _previewBorder.Effect = new DropShadowEffect { Color = color, BlurRadius = 22, ShadowDepth = 0, Opacity = 0.32 };
        }

        private void ApplyIconsTest()
        {
            _iconsOverlay.Visibility = _iconsTest ? Visibility.Visible : Visibility.Collapsed;
            _btnIconsText.Text = _iconsTest ? "✓ Probando con iconos" : "Probar con iconos";
            _btnIconsText.Foreground = Brushes.White;
            _btnIcons.Background = _iconsTest ? Solid(Accent.R, Accent.G, Accent.B, 170) : Solid(0x00, 0x00, 0x00, 140);
            // Un efecto «detrás de los iconos» se dibuja bajo ellos; los demás, por encima (como en un panel real).
            Panel.SetZIndex(_previewVisual, _recipeBehindIcons ? 0 : 2);
        }

        private void StartPreview(StoreItem item)
        {
            StopPreview();
            if (_host == null || _host.IsDisposed || !FxLibrary.TryGetBuiltin(item.Id, out FxRecipe recipe)) return;
            _recipeBehindIcons = recipe.BehindIcons;
            try
            {
                _previewInstance = _host.CreateInstance(recipe);
                _host.FrameAdvanced += OnPreviewFrame;
                SynchronizePreview();
            }
            catch (Exception ex) { Logger.Warn($"Tienda: no se pudo iniciar la vista previa FX de '{item.Id}'.", ex); }
        }

        private void StopPreview()
        {
            if (!_previewInstance.HasValue) return;
            if (_host != null && !_host.IsDisposed)
            {
                _host.FrameAdvanced -= OnPreviewFrame;
                try { _host.DestroyInstance(_previewInstance.Value); }
                catch (Exception ex) { Logger.Warn("Tienda: no se pudo liberar la instancia de vista previa.", ex); }
            }
            _previewInstance = null;
            _previewVisual.SetFrames(Array.Empty<FxRenderFrame>());
        }

        /// <summary>Arranca, pausa o reanuda el visor según sea visible: con la página oculta no se simula ni se dibuja nada.</summary>
        private void SynchronizePreview()
        {
            if (_host == null || _host.IsDisposed || !_previewInstance.HasValue) return;
            if (!IsLoaded || !IsVisible)
            {
                if (_host.TryGetSnapshot(_previewInstance.Value, out FxInstanceSnapshot? hidden) && hidden?.State == FxInstanceState.Running)
                    _host.PauseInstance(_previewInstance.Value, FxPauseReason.OwnerHidden);
                return;
            }

            FxSurfaceSize size = new(_previewVisual.ActualWidth, _previewVisual.ActualHeight);
            _host.ResizeInstance(_previewInstance.Value, size.IsValid ? size : FxSurfaceSize.Empty);
            if (!size.IsValid) return;
            if (_host.TryGetSnapshot(_previewInstance.Value, out FxInstanceSnapshot? state) && state != null)
            {
                if (state.State == FxInstanceState.Created) _host.StartInstance(_previewInstance.Value);
                else if (state.State == FxInstanceState.Paused && (state.PauseReasons & FxPauseReason.OwnerHidden) != 0)
                    _host.ResumeInstance(_previewInstance.Value, FxPauseReason.OwnerHidden);
            }
            RefreshPreviewFrame();
        }

        private void OnPreviewFrame() => RefreshPreviewFrame();

        private void ForwardPreviewPointer(MouseEventArgs e, bool pressed)
        {
            if (_host == null || _host.IsDisposed || !_previewInstance.HasValue) return;
            Point point = e.GetPosition(_previewVisual);
            _host.SetPointer(_previewInstance.Value, point.X, point.Y, inside: true, pressed);
        }

        private void RefreshPreviewFrame()
        {
            if (_host == null || _host.IsDisposed || !_previewInstance.HasValue) return;
            if (_host.TryGetRenderFrame(_previewInstance.Value, out FxRenderFrame? frame) && frame != null)
                _previewVisual.SetFrames(new[] { frame });
        }

        // ── Filtro y buscador ──────────────────────────────────────────────────
        private void ApplyFilter()
        {
            string query = Fold(_search.Text.Trim());
            int visible = 0;
            foreach (StoreItem item in StoreCatalog.AllItems)
            {
                bool match = StoreCatalog.MatchesCategory(item, _filter) &&
                             (query.Length == 0 || query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => _searchText[item.Id].Contains(word)));
                _cards[item.Id].Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (match) visible++;
            }
            _tbEmpty.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
            _tbListTitle.Text = $"EFECTOS · {visible} DE {StoreCatalog.AllItems.Count}";

            // Si el efecto elegido queda oculto por el filtro, se pasa al primero que sí se ve.
            if (_selected != null && _cards[_selected.Id].Visibility != Visibility.Visible && visible > 0)
                Select(StoreCatalog.AllItems.First(i => _cards[i.Id].Visibility == Visibility.Visible));
        }

        private void RefreshSelectionUi()
        {
            int installedCount = 0;
            foreach (StoreItem item in StoreCatalog.AllItems)
            {
                Color color = ParseColor(item.Color);
                bool installed = StoreCatalog.IsInstalled(item);
                bool selected = _selected != null && _selected.Id == item.Id;
                if (installed) installedCount++;

                var (pill, text) = _pills[item.Id];
                StylePill(pill, text, installed, item.IsFree, color);

                Border card = _cards[item.Id];
                card.BorderBrush = selected ? new SolidColorBrush(Color.FromArgb(230, color.R, color.G, color.B)) : Solid(Line);
                card.Background = selected ? new SolidColorBrush(Mix(color, Card, 0.90)) : Solid(Card);
                card.Effect = selected ? new DropShadowEffect { Color = color, BlurRadius = 16, ShadowDepth = 0, Opacity = 0.5 } : null;
            }
            _tbCount.Text = $"{installedCount} / {StoreCatalog.AllItems.Count} instalados";
            _tbListTitle.Text = $"EFECTOS · {StoreCatalog.AllItems.Count(i => _cards[i.Id].Visibility == Visibility.Visible)} DE {StoreCatalog.AllItems.Count}";

            if (_selected == null) return;
            Color accent = ParseColor(_selected.Color);
            bool isInstalled = StoreCatalog.IsInstalled(_selected);
            StylePill(_namePill, _namePillText, isInstalled, _selected.IsFree, accent);

            if (isInstalled)
            {
                _btnActionText.Text = "✓ Instalado";
                _btnAction.Background = Solid(0x10, 0x3B, 0x2B);
                _btnAction.BorderBrush = Solid(0x34, 0xD3, 0x99);
                _btnAction.IsHitTestVisible = false;
                _btnAction.Opacity = 1;
                _btnAction.Cursor = Cursors.Arrow;
                _btnRemove.Visibility = Visibility.Visible;
            }
            else
            {
                bool canInstall = _selected.IsFree;
                _btnActionText.Text = canInstall ? "Instalar gratis" : "No disponible";
                _btnAction.Background = new SolidColorBrush(Mix(accent, Color.FromRgb(0x08, 0x08, 0x14), 0.52));
                _btnAction.BorderBrush = new SolidColorBrush(accent);
                _btnAction.IsHitTestVisible = canInstall;
                _btnAction.Opacity = canInstall ? 1.0 : 0.45;
                _btnAction.Cursor = Cursors.Hand;
                _btnRemove.Visibility = Visibility.Collapsed;
            }
        }

        private static void StylePill(Border pill, TextBlock text, bool installed, bool free, Color accent)
        {
            if (installed)
            {
                text.Text = "✓ Instalado";
                text.Foreground = Solid(0x6E, 0xE7, 0xB7);
                pill.Background = Solid(0x10, 0x3B, 0x2B);
                pill.BorderBrush = Solid(0x1F, 0x7A, 0x57);
            }
            else
            {
                text.Text = free ? "Gratis" : "De pago";
                text.Foreground = new SolidColorBrush(Mix(accent, Colors.White, 0.45));
                pill.Background = new SolidColorBrush(Color.FromArgb(38, accent.R, accent.G, accent.B));
                pill.BorderBrush = new SolidColorBrush(Color.FromArgb(110, accent.R, accent.G, accent.B));
            }
        }

        private void Action_Click(object sender, MouseButtonEventArgs e)
        {
            if (_selected == null) return;
            StoreItem item = _selected;
            if (StoreCatalog.IsInstalled(item)) return;   // ya instalado: solo «Quitar» lo desinstala
            try
            {
                if (StoreCatalog.Install(item, out string error))
                {
                    Logger.Info($"Tienda: «{item.Name}» instalado.");
                    SetStatus($"«{item.Name}» instalado. Ya aparece en Temas.", false);
                }
                else
                {
                    Logger.Warn($"Tienda: no se pudo instalar «{item.Name}»: {error}");
                    SetStatus("No se pudo instalar: " + error, true);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("Tienda: error inesperado al instalar.", ex);
                SetStatus("Ocurrió un error inesperado.", true);
            }
            RefreshSelectionUi();
        }

        private void Remove_Click(object sender, MouseButtonEventArgs e)
        {
            if (_selected == null) return;
            StoreItem item = _selected;
            try
            {
                if (StoreCatalog.Uninstall(item))
                {
                    Logger.Info($"Tienda: «{item.Name}» quitado.");
                    SetStatus($"«{item.Name}» quitado de Temas.", false);
                }
                else SetStatus("No se pudo quitar el efecto.", true);
            }
            catch (Exception ex)
            {
                Logger.Warn("Tienda: error inesperado al quitar.", ex);
                SetStatus("Ocurrió un error inesperado.", true);
            }
            RefreshSelectionUi();
        }

        private void SetStatus(string text, bool isError)
        {
            _tbStatus.Text = text;
            _tbStatus.Foreground = isError ? Solid(0xFC, 0xA5, 0xA5) : Solid(0x6E, 0xE7, 0xB7);
        }

        // ── Utilidades ─────────────────────────────────────────────────────────
        /// <summary>Minúsculas y sin tildes, para que «aurora» encuentre «Áurora» y «niebla» encuentre «Niebla».</summary>
        private static string Fold(string value)
        {
            string decomposed = value.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            return sb.ToString().ToLowerInvariant();
        }

        private static Color Mix(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            return Color.FromRgb(
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        private static SolidColorBrush Solid(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static SolidColorBrush Solid(byte r, byte g, byte b, byte a = 255) => Solid(Color.FromArgb(a, r, g, b));

        private static Color ParseColor(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Colors.White; }
        }
    }
}
