using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>
    /// Tienda de efectos (gratuita por ahora). Izquierda: catálogo; derecha: vista previa en vivo del efecto elegido y
    /// botón Instalar / Quitar. Instalar escribe un .kuid en la carpeta Mods (ver <see cref="StoreCatalog"/>).
    /// Ventana construida en código, como <see cref="ColorPickerDialog"/>.
    /// </summary>
    public sealed class StoreWindow : Window
    {
        /// <summary>Se dispara tras instalar o quitar un artículo, para que la ventana de configuración refresque sus listas.</summary>
        public event Action? ModsChanged;

        private readonly string _modsFolder = FencePanel.ModsFolderPath;
        private readonly Dictionary<string, Border> _cards = new Dictionary<string, Border>();
        private readonly Dictionary<string, TextBlock> _badges = new Dictionary<string, TextBlock>();
        private readonly Grid _previewHost = new Grid();
        private readonly TextBlock _tbName = new TextBlock();
        private readonly TextBlock _tbDesc = new TextBlock();
        private readonly TextBlock _tbHint = new TextBlock();
        private readonly TextBlock _tbStatus = new TextBlock();
        private readonly Border _btnAction = new Border();
        private readonly TextBlock _btnActionText = new TextBlock();
        private ParticleOverlay? _overlay;
        private StoreItem? _selected;

        public StoreWindow()
        {
            Title = "KUID · Tienda";
            Width = 780;
            Height = 540;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontFamily = new FontFamily("Segoe UI");

            BuildUI();
            KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

            if (StoreCatalog.Items.Count > 0) Select(StoreCatalog.Items[0]);
        }

        protected override void OnClosed(EventArgs e)
        {
            StopPreview();
            base.OnClosed(e);
        }

        // ── Construcción de la interfaz ────────────────────────────────────────
        private void BuildUI()
        {
            var root = new Border
            {
                Background = Solid(0x0C, 0x0C, 0x18),
                BorderBrush = Solid(0x40, 0xFF, 0xFF, 0xFF),
                BorderThickness = new Thickness(1)
            };

            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            layout.Children.Add(BuildTitleBar());

            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(body, 1);

            UIElement left = BuildCatalogColumn();
            Grid.SetColumn(left, 0);
            body.Children.Add(left);

            UIElement right = BuildDetailColumn();
            Grid.SetColumn(right, 1);
            body.Children.Add(right);

            layout.Children.Add(body);
            root.Child = layout;
            Content = root;
        }

        private UIElement BuildTitleBar()
        {
            var bar = new Grid { Background = Solid(0x06, 0x06, 0x0F) };
            bar.Children.Add(new TextBlock
            {
                Text = "🛍  Tienda de efectos",
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            });

            var close = new TextBlock
            {
                Text = "✕",
                Foreground = Solid(0x80, 0x80, 0xA0),
                FontSize = 13,
                Padding = new Thickness(14, 0, 14, 0),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Cursor = Cursors.Hand,
                ToolTip = "Cerrar (Esc)"
            };
            close.MouseLeftButtonUp += (_, _) => Close();
            bar.Children.Add(close);

            bar.MouseLeftButtonDown += (_, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && !ReferenceEquals(e.OriginalSource, close)) DragMove();
            };
            return bar;
        }

        private UIElement BuildCatalogColumn()
        {
            var list = new StackPanel { Margin = new Thickness(12, 12, 12, 12) };
            list.Children.Add(new TextBlock
            {
                Text = $"EFECTOS · {StoreCatalog.Items.Count} DISPONIBLES",
                Foreground = Solid(0x38, 0xBD, 0xF8),
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(2, 0, 0, 8)
            });

            foreach (StoreItem item in StoreCatalog.Items)
                list.Children.Add(BuildCard(item));

            return new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = list
            };
        }

        private Border BuildCard(StoreItem item)
        {
            var dot = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(ParseColor(item.Color)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock
            {
                Text = item.Name,
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            });
            texts.Children.Add(new TextBlock
            {
                Text = item.IsFree ? "Gratis" : "De pago",
                Foreground = Solid(0x64, 0x74, 0x8B),
                FontSize = 10
            });

            var badge = new TextBlock
            {
                Text = "✓ Instalado",
                Foreground = Solid(0x6E, 0xE7, 0xB7),
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _badges[item.Id] = badge;

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(dot, 0);
            Grid.SetColumn(texts, 1);
            Grid.SetColumn(badge, 2);
            row.Children.Add(dot);
            row.Children.Add(texts);
            row.Children.Add(badge);

            var card = new Border
            {
                Background = Solid(0x12, 0x12, 0x1F),
                BorderBrush = Solid(0x1E, 0x29, 0x3B),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
                Child = row
            };
            card.MouseLeftButtonUp += (_, _) => Select(item);
            _cards[item.Id] = card;
            return card;
        }

        private UIElement BuildDetailColumn()
        {
            var column = new Grid { Margin = new Thickness(0, 12, 12, 12) };
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Vista previa: fondo oscuro con degradado y, encima, el efecto en vivo.
            var previewBg = new LinearGradientBrush(Color.FromRgb(0x14, 0x1B, 0x2E), Color.FromRgb(0x07, 0x09, 0x12), 90);
            previewBg.Freeze();
            var preview = new Border
            {
                Background = previewBg,
                BorderBrush = Solid(0x1E, 0x29, 0x3B),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                ClipToBounds = true,
                Child = _previewHost
            };
            Grid.SetRow(preview, 0);
            column.Children.Add(preview);

            _tbName.Foreground = Brushes.White;
            _tbName.FontSize = 17;
            _tbName.FontWeight = FontWeights.SemiBold;

            _tbDesc.Foreground = Solid(0xCB, 0xD5, 0xE1);
            _tbDesc.FontSize = 12;
            _tbDesc.TextWrapping = TextWrapping.Wrap;
            _tbDesc.Margin = new Thickness(0, 4, 0, 0);

            _tbHint.Foreground = Solid(0x64, 0x74, 0x8B);
            _tbHint.FontSize = 10.5;
            _tbHint.TextWrapping = TextWrapping.Wrap;
            _tbHint.Margin = new Thickness(0, 8, 0, 0);

            _btnActionText.Foreground = Brushes.White;
            _btnActionText.FontSize = 12;
            _btnActionText.FontWeight = FontWeights.SemiBold;
            _btnActionText.HorizontalAlignment = HorizontalAlignment.Center;
            _btnAction.Child = _btnActionText;
            _btnAction.CornerRadius = new CornerRadius(8);
            _btnAction.Padding = new Thickness(22, 9, 22, 9);
            _btnAction.HorizontalAlignment = HorizontalAlignment.Left;
            _btnAction.Margin = new Thickness(0, 12, 0, 0);
            _btnAction.Cursor = Cursors.Hand;
            _btnAction.MouseLeftButtonUp += Action_Click;

            _tbStatus.FontSize = 11;
            _tbStatus.TextWrapping = TextWrapping.Wrap;
            _tbStatus.Margin = new Thickness(0, 8, 0, 0);

            var info = new StackPanel { Margin = new Thickness(2, 14, 2, 0) };
            info.Children.Add(_tbName);
            info.Children.Add(_tbDesc);
            info.Children.Add(_tbHint);
            info.Children.Add(_btnAction);
            info.Children.Add(_tbStatus);
            Grid.SetRow(info, 1);
            column.Children.Add(info);

            return column;
        }

        // ── Lógica ─────────────────────────────────────────────────────────────
        private void Select(StoreItem item)
        {
            _selected = item;
            _tbName.Text = item.Name;
            _tbDesc.Text = item.Description;
            _tbHint.Text = "Al instalarlo aparece en Animaciones como «📦  " +
                           System.IO.Path.GetFileNameWithoutExtension(StoreCatalog.FileNameFor(item)) + "».";
            SetStatus(string.Empty, false);
            StartPreview(item);
            RefreshSelectionUi();
        }

        private void StartPreview(StoreItem item)
        {
            StopPreview();
            if (!AnimationThemes.TryParseTypeName(item.Type, out ParticleKind kind)) return;

            var overlay = new ParticleOverlay(kind) { IsHitTestVisible = false };
            overlay.Configure(ParseColor(item.Color), item.Speed, item.Density);
            _previewHost.Children.Add(overlay);
            _overlay = overlay;
        }

        private void StopPreview()
        {
            if (_overlay == null) return;
            try { _overlay.Stop(); } catch (Exception ex) { Logger.Warn("Tienda: no se pudo detener la vista previa.", ex); }
            _previewHost.Children.Remove(_overlay);
            _overlay = null;
        }

        private void RefreshSelectionUi()
        {
            foreach (StoreItem item in StoreCatalog.Items)
            {
                bool installed = StoreCatalog.IsInstalled(item, _modsFolder);
                bool selected = _selected != null && _selected.Id == item.Id;
                _badges[item.Id].Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
                _cards[item.Id].BorderBrush = selected ? Solid(0x38, 0xBD, 0xF8) : Solid(0x1E, 0x29, 0x3B);
                _cards[item.Id].Background = selected ? Solid(0x16, 0x1E, 0x33) : Solid(0x12, 0x12, 0x1F);
            }

            if (_selected == null) return;
            bool isInstalled = StoreCatalog.IsInstalled(_selected, _modsFolder);
            bool canClick = isInstalled || _selected.IsFree;
            _btnActionText.Text = isInstalled ? "Quitar" : (_selected.IsFree ? "Instalar gratis" : "No disponible");
            _btnAction.Background = isInstalled ? Solid(0x47, 0x1F, 0x2B) : Solid(0x1D, 0x6F, 0xD1);
            _btnAction.Opacity = canClick ? 1.0 : 0.45;
            _btnAction.IsHitTestVisible = canClick;
        }

        private void Action_Click(object sender, MouseButtonEventArgs e)
        {
            if (_selected == null) return;
            StoreItem item = _selected;
            try
            {
                if (StoreCatalog.IsInstalled(item, _modsFolder))
                {
                    if (StoreCatalog.Uninstall(item, _modsFolder))
                    {
                        Logger.Info($"Tienda: «{item.Name}» quitado.");
                        SetStatus($"«{item.Name}» quitado.", false);
                        ModsChanged?.Invoke();
                    }
                    else SetStatus("No se pudo quitar el archivo.", true);
                }
                else if (StoreCatalog.Install(item, _modsFolder, out string error))
                {
                    Logger.Info($"Tienda: «{item.Name}» instalado.");
                    SetStatus($"«{item.Name}» instalado. Ya puedes elegirlo en Animaciones.", false);
                    ModsChanged?.Invoke();
                }
                else
                {
                    Logger.Warn($"Tienda: no se pudo instalar «{item.Name}»: {error}");
                    SetStatus("No se pudo instalar: " + error, true);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("Tienda: error inesperado al instalar o quitar.", ex);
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
        private static SolidColorBrush Solid(byte r, byte g, byte b, byte a = 255)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Color ParseColor(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Colors.White; }
        }
    }
}
