using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>
    /// Tienda de efectos (gratuita por ahora), para la página «Tienda» de la configuración.
    /// Izquierda: catálogo; derecha: vista previa en vivo y botones Instalar / Actualizar / Quitar.
    /// El catálogo se descarga de internet (ver <see cref="StoreCatalogService"/>); sin conexión usa la última copia
    /// guardada o, en su defecto, el catálogo incluido en la app. Construida en código.
    /// </summary>
    public sealed class StorePanel : UserControl
    {
        /// <summary>Se dispara tras instalar, actualizar o quitar un artículo, para que la configuración refresque sus listas.</summary>
        public event Action? ModsChanged;

        private readonly string _modsFolder = FencePanel.ModsFolderPath;
        private readonly string _cacheFolder = System.IO.Path.Combine(StorageService.RootFolder, "Store");

        private readonly Dictionary<string, Border> _cards = new Dictionary<string, Border>();
        private readonly Dictionary<string, TextBlock> _badges = new Dictionary<string, TextBlock>();
        private readonly StackPanel _listPanel = new StackPanel { Margin = new Thickness(14, 4, 10, 14) };
        private readonly TextBlock _tbCount = new TextBlock();
        private readonly TextBlock _tbSource = new TextBlock();
        private readonly Grid _previewHost = new Grid();
        private readonly TextBlock _tbName = new TextBlock();
        private readonly TextBlock _tbDesc = new TextBlock();
        private readonly TextBlock _tbHint = new TextBlock();
        private readonly TextBlock _tbStatus = new TextBlock();
        private readonly Border _btnAction = new Border();
        private readonly TextBlock _btnActionText = new TextBlock();
        private readonly Border _btnRemove = new Border();

        private IReadOnlyList<StoreItem> _items = StoreCatalog.Items;
        private ParticleOverlay? _overlay;
        private StoreItem? _selected;
        private CancellationTokenSource? _cts;

        public StorePanel()
        {
            // La página de configuración se desplaza en vertical, así que el panel necesita una altura propia.
            Height = 440;
            FontFamily = new FontFamily("Segoe UI");

            BuildUI();
            Loaded += (_, _) => { if (_overlay == null && _selected != null) StartPreview(_selected); };
            Unloaded += (_, _) =>
            {
                try { _cts?.Cancel(); } catch { /* ya liberado */ }
                StopPreview();
            };

            // Se muestra al instante el catálogo incluido en la app; en cuanto llegue el de internet se sustituye.
            RebuildCatalog(StoreCatalog.Items, StoreCatalogSource.BuiltIn);
            _ = LoadCatalogAsync();
        }

        // ── Construcción de la interfaz ────────────────────────────────────────
        private void BuildUI()
        {
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement left = BuildCatalogColumn();
            Grid.SetColumn(left, 0);
            body.Children.Add(left);

            UIElement right = BuildDetailColumn();
            Grid.SetColumn(right, 1);
            body.Children.Add(right);

            Content = new Border
            {
                Background = Solid(0x0D, 0x12, 0x1D),
                BorderBrush = Solid(0x16, 0x20, 0x34),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Child = body
            };
        }

        private UIElement BuildCatalogColumn()
        {
            var column = new Grid();
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _tbCount.Foreground = Solid(0x38, 0xBD, 0xF8);
            _tbCount.FontSize = 9.5;
            _tbCount.FontWeight = FontWeights.Bold;

            _tbSource.Foreground = Solid(0x64, 0x74, 0x8B);
            _tbSource.FontSize = 10;
            _tbSource.TextWrapping = TextWrapping.Wrap;
            _tbSource.Margin = new Thickness(0, 2, 0, 0);

            var refresh = new TextBlock
            {
                Text = "↻ Actualizar",
                Foreground = Solid(0x38, 0xBD, 0xF8),
                FontSize = 10,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                ToolTip = "Buscar efectos nuevos"
            };
            refresh.MouseLeftButtonUp += (_, _) => { _ = LoadCatalogAsync(); };

            var texts = new StackPanel();
            texts.Children.Add(_tbCount);
            texts.Children.Add(_tbSource);

            var header = new Grid { Margin = new Thickness(16, 14, 14, 8) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(texts, 0);
            Grid.SetColumn(refresh, 1);
            header.Children.Add(texts);
            header.Children.Add(refresh);
            Grid.SetRow(header, 0);
            column.Children.Add(header);

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _listPanel
            };
            Grid.SetRow(scroll, 1);
            column.Children.Add(scroll);
            return column;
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

            var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
            nameRow.Children.Add(new TextBlock
            {
                Text = item.Name,
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            });
            if (item.IsNew)
                nameRow.Children.Add(new TextBlock
                {
                    Text = "NUEVO",
                    Foreground = Solid(0xFC, 0xD3, 0x4D),
                    FontSize = 8.5,
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0)
                });

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(nameRow);
            texts.Children.Add(new TextBlock
            {
                Text = item.IsFree ? "Gratis" : "De pago",
                Foreground = Solid(0x64, 0x74, 0x8B),
                FontSize = 10
            });

            var badge = new TextBlock
            {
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
                Background = Solid(0x09, 0x0E, 0x17),
                BorderBrush = Solid(0x16, 0x22, 0x38),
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
            var column = new Grid { Margin = new Thickness(4, 14, 14, 14) };
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Vista previa: fondo oscuro con degradado y, encima, el efecto en vivo.
            var previewBg = new LinearGradientBrush(Color.FromRgb(0x14, 0x1B, 0x2E), Color.FromRgb(0x07, 0x09, 0x12), 90);
            previewBg.Freeze();
            var preview = new Border
            {
                Background = previewBg,
                BorderBrush = Solid(0x16, 0x22, 0x38),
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
            _tbHint.Margin = new Thickness(0, 6, 0, 0);

            _btnActionText.Foreground = Brushes.White;
            _btnActionText.FontSize = 12;
            _btnActionText.FontWeight = FontWeights.SemiBold;
            _btnActionText.HorizontalAlignment = HorizontalAlignment.Center;
            _btnAction.Child = _btnActionText;
            _btnAction.CornerRadius = new CornerRadius(8);
            _btnAction.Padding = new Thickness(22, 9, 22, 9);
            _btnAction.Margin = new Thickness(0, 0, 8, 0);
            _btnAction.Cursor = Cursors.Hand;
            _btnAction.MouseLeftButtonUp += Action_Click;

            _btnRemove.Child = new TextBlock
            {
                Text = "Quitar",
                Foreground = Solid(0xFC, 0xA5, 0xA5),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _btnRemove.Background = Solid(0x47, 0x1F, 0x2B);
            _btnRemove.CornerRadius = new CornerRadius(8);
            _btnRemove.Padding = new Thickness(18, 9, 18, 9);
            _btnRemove.Cursor = Cursors.Hand;
            _btnRemove.Visibility = Visibility.Collapsed;
            _btnRemove.MouseLeftButtonUp += Remove_Click;

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            buttons.Children.Add(_btnAction);
            buttons.Children.Add(_btnRemove);

            _tbStatus.FontSize = 11;
            _tbStatus.TextWrapping = TextWrapping.Wrap;
            _tbStatus.Margin = new Thickness(0, 6, 0, 0);

            var info = new StackPanel { Margin = new Thickness(2, 12, 2, 0) };
            info.Children.Add(_tbName);
            info.Children.Add(_tbDesc);
            info.Children.Add(_tbHint);
            info.Children.Add(buttons);
            info.Children.Add(_tbStatus);
            Grid.SetRow(info, 1);
            column.Children.Add(info);

            return column;
        }

        // ── Catálogo ───────────────────────────────────────────────────────────
        private async Task LoadCatalogAsync()
        {
            try { _cts?.Cancel(); } catch { /* ya liberado */ }
            var cts = new CancellationTokenSource();
            _cts = cts;
            _tbSource.Text = "Buscando novedades…";
            try
            {
                StoreCatalogResult result = await StoreCatalogService.LoadAsync(_cacheFolder, cts.Token);
                if (cts.IsCancellationRequested) return;
                RebuildCatalog(result.Items, result.Source);
                if (result.Skipped > 0)
                    Logger.Warn($"Tienda: {result.Skipped} artículo(s) del catálogo se descartaron por no ser válidos.");
            }
            catch (OperationCanceledException) { /* se cerró la página o se pidió otra búsqueda */ }
            catch (Exception ex)
            {
                Logger.Warn("Tienda: no se pudo cargar el catálogo.", ex);
                _tbSource.Text = "No se pudo actualizar el catálogo.";
            }
        }

        private void RebuildCatalog(IReadOnlyList<StoreItem> items, StoreCatalogSource source)
        {
            string? keepId = _selected?.Id;
            _items = items;

            _listPanel.Children.Clear();
            _cards.Clear();
            _badges.Clear();
            foreach (StoreItem item in items)
                _listPanel.Children.Add(BuildCard(item));

            _tbCount.Text = $"EFECTOS · {items.Count} DISPONIBLES";
            _tbSource.Text = source switch
            {
                StoreCatalogSource.Remote => "Catálogo al día.",
                StoreCatalogSource.Cache => "Sin conexión: se muestra el último catálogo guardado.",
                _ => "Sin conexión: se muestra el catálogo incluido en la app."
            };

            StoreItem? target = items.FirstOrDefault(i => i.Id == keepId) ?? items.FirstOrDefault();
            if (target == null) { _selected = null; return; }

            if (_selected != null && _selected.Id == target.Id)
            {
                // Mismo artículo: solo se reinicia la vista previa si el autor cambió su aspecto.
                bool sameLook = _selected == target;
                _selected = target;
                ShowDetails(target);
                if (!sameLook || _overlay == null) StartPreview(target);
                RefreshSelectionUi();
            }
            else Select(target);
        }

        // ── Selección y vista previa ───────────────────────────────────────────
        private void Select(StoreItem item)
        {
            _selected = item;
            ShowDetails(item);
            SetStatus(string.Empty, false);
            StartPreview(item);
            RefreshSelectionUi();
        }

        private void ShowDetails(StoreItem item)
        {
            _tbName.Text = item.Name;
            _tbDesc.Text = item.Description;
            _tbHint.Text = "Al instalarlo aparece en Tema y Colores → Animaciones como «📦  " +
                           System.IO.Path.GetFileNameWithoutExtension(StoreCatalog.FileNameFor(item)) + "».";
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
            foreach (StoreItem item in _items)
            {
                bool installed = StoreCatalog.IsInstalled(item, _modsFolder);
                bool outdated = installed && StoreCatalog.IsOutdated(item, _modsFolder);
                bool selected = _selected != null && _selected.Id == item.Id;

                TextBlock badge = _badges[item.Id];
                badge.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
                badge.Text = outdated ? "⟳ Actualización" : "✓ Instalado";
                badge.Foreground = outdated ? Solid(0xFC, 0xD3, 0x4D) : Solid(0x6E, 0xE7, 0xB7);

                _cards[item.Id].BorderBrush = selected ? Solid(0x38, 0xBD, 0xF8) : Solid(0x16, 0x22, 0x38);
                _cards[item.Id].Background = selected ? Solid(0x12, 0x1B, 0x2E) : Solid(0x09, 0x0E, 0x17);
            }

            if (_selected == null) return;
            bool isInstalled = StoreCatalog.IsInstalled(_selected, _modsFolder);
            bool isOutdated = isInstalled && StoreCatalog.IsOutdated(_selected, _modsFolder);
            bool canClick = isInstalled || _selected.IsFree;

            _btnActionText.Text = isOutdated ? "Actualizar"
                                : isInstalled ? "Quitar"
                                : _selected.IsFree ? "Instalar gratis" : "No disponible";
            _btnAction.Background = (isInstalled && !isOutdated) ? Solid(0x47, 0x1F, 0x2B) : Solid(0x1D, 0x6F, 0xD1);
            _btnAction.Opacity = canClick ? 1.0 : 0.45;
            _btnAction.IsHitTestVisible = canClick;
            _btnRemove.Visibility = isOutdated ? Visibility.Visible : Visibility.Collapsed;
        }

        // ── Acciones ───────────────────────────────────────────────────────────
        private void Action_Click(object sender, MouseButtonEventArgs e)
        {
            if (_selected == null) return;
            StoreItem item = _selected;
            try
            {
                bool installed = StoreCatalog.IsInstalled(item, _modsFolder);
                bool outdated = installed && StoreCatalog.IsOutdated(item, _modsFolder);

                if (installed && !outdated)
                {
                    RemoveItem(item);
                }
                else if (StoreCatalog.Install(item, _modsFolder, out string error))
                {
                    Logger.Info($"Tienda: «{item.Name}» {(outdated ? "actualizado" : "instalado")}.");
                    SetStatus(outdated ? $"«{item.Name}» actualizado." : $"«{item.Name}» instalado. Ya puedes elegirlo en Animaciones.", false);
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

        private void Remove_Click(object sender, MouseButtonEventArgs e)
        {
            if (_selected == null) return;
            try { RemoveItem(_selected); }
            catch (Exception ex)
            {
                Logger.Warn("Tienda: error inesperado al quitar.", ex);
                SetStatus("Ocurrió un error inesperado.", true);
            }
            RefreshSelectionUi();
        }

        private void RemoveItem(StoreItem item)
        {
            if (StoreCatalog.Uninstall(item, _modsFolder))
            {
                Logger.Info($"Tienda: «{item.Name}» quitado.");
                SetStatus($"«{item.Name}» quitado.", false);
                ModsChanged?.Invoke();
            }
            else SetStatus("No se pudo quitar el archivo.", true);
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
