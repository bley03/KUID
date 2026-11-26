using KUID.Models;
using KUID.Services;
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
        // ── Vista previa en tiempo real de los paneles ────────────────────────
        private void InitializeLivePreview()
        {
            if (LivePreviewPanelsHost == null) return;
            LivePreviewPanelsHost.Children.Clear();
            _previewPanels.Clear();

            var fenceSources = new List<(string Title, List<FenceShortcut> Shortcuts)>();

            if (FenceManager.Instance.Fences.Count > 0)
            {
                foreach (var fence in FenceManager.Instance.Fences)
                {
                    fenceSources.Add((fence.FenceTitle, fence.Shortcuts.ToList()));
                }
            }
            else if (System.IO.File.Exists(StorageService.LayoutFile))
            {
                try
                {
                    string json = System.IO.File.ReadAllText(StorageService.LayoutFile);
                    var list = Newtonsoft.Json.JsonConvert.DeserializeObject<List<FenceData>>(json);
                    if (list != null && list.Count > 0)
                    {
                        foreach (var fd in list)
                        {
                            var scList = new List<FenceShortcut>();
                            if (fd.Shortcuts != null)
                            {
                                foreach (var s in fd.Shortcuts)
                                {
                                    ImageSource? icon = null;
                                    try { icon = IconLoader.LoadIcon(s.Path); } catch { }
                                    scList.Add(new FenceShortcut { Name = s.Name, Path = s.Path, Icon = icon });
                                }
                            }
                            fenceSources.Add((fd.Title, scList));
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Debug("No se pudo cargar layout.json para preview", ex);
                }
            }

            if (fenceSources.Count == 0)
            {
                fenceSources.Add(("APPS DIARIAS", new List<FenceShortcut>
                {
                    new() { Name = "Google Chrome" },
                    new() { Name = "Discord" },
                    new() { Name = "Steam" },
                    new() { Name = "Epic Games" },
                    new() { Name = "Blender 5.1" },
                    new() { Name = "Audacity" }
                }));
                fenceSources.Add(("JUEGOS", new List<FenceShortcut>
                {
                    new() { Name = "Genshin Impact" },
                    new() { Name = "Dying Light" },
                    new() { Name = "CS 2" },
                    new() { Name = "Fortnite" },
                    new() { Name = "Warframe" }
                }));
            }

            foreach (var src in fenceSources)
            {
                var model = new PreviewPanelModel { Title = src.Title };

                var outer = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 10, 0),
                    MinWidth = 270,
                    Height = 142,
                    ClipToBounds = true,
                    Background = Brushes.Transparent
                };

                var rootGrid = new Grid();

                var bgBorder = new Border
                {
                    CornerRadius = new CornerRadius(3)
                };
                rootGrid.Children.Add(bgBorder);

                var fxGrid = new Grid
                {
                    ClipToBounds = true,
                    IsHitTestVisible = false
                };
                rootGrid.Children.Add(fxGrid);
                model.FxHost = fxGrid;

                var contentGrid = new Grid();
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
                contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                var titleBar = new Border
                {
                    CornerRadius = new CornerRadius(3, 3, 0, 0)
                };
                var titleGrid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
                titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var accent = new Rectangle
                {
                    Width = 2,
                    Height = 14,
                    RadiusX = 1,
                    RadiusY = 1,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                Grid.SetColumn(accent, 0);
                titleGrid.Children.Add(accent);

                var titleSp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var titleTb = new TextBlock
                {
                    Text = src.Title,
                    Foreground = Brushes.White,
                    FontSize = 11,
                    FontWeight = FontWeights.Medium,
                    VerticalAlignment = VerticalAlignment.Center
                };
                titleSp.Children.Add(titleTb);

                Grid.SetColumn(titleSp, 1);
                titleGrid.Children.Add(titleSp);

                var btnsSp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var btnLock = CreatePreviewButton("🔒");
                var btnPin = CreatePreviewButton("📌");
                var btnCollapse = CreatePreviewButton("➖");
                var btnSettings = CreatePreviewButton("⚙");
                var btnDelete = CreatePreviewButton("🗑", "#F06060");

                btnsSp.Children.Add(btnLock);
                btnsSp.Children.Add(btnPin);
                btnsSp.Children.Add(btnCollapse);
                btnsSp.Children.Add(btnSettings);
                btnsSp.Children.Add(btnDelete);

                Grid.SetColumn(btnsSp, 2);
                titleGrid.Children.Add(btnsSp);

                titleBar.Child = titleGrid;
                Grid.SetRow(titleBar, 0);
                contentGrid.Children.Add(titleBar);

                var scroll = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    PanningMode = PanningMode.HorizontalOnly
                };
                var itemsSp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(8, 6, 8, 6),
                    VerticalAlignment = VerticalAlignment.Center
                };

                foreach (var sc in src.Shortcuts)
                {
                    var itemSp = new StackPanel
                    {
                        Width = 54,
                        Margin = new Thickness(2, 0, 2, 0),
                        HorizontalAlignment = HorizontalAlignment.Center
                    };

                    var img = new Image
                    {
                        Width = 36,
                        Height = 36,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 0, 0, 3),
                        Stretch = Stretch.Uniform,
                        UseLayoutRounding = true,
                        SnapsToDevicePixels = true
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

                    ImageSource? iconSrc = sc.Icon;
                    if (iconSrc == null && !string.IsNullOrWhiteSpace(sc.Path))
                    {
                        try { iconSrc = IconLoader.LoadIcon(sc.Path); } catch { }
                    }

                    if (iconSrc != null)
                    {
                        img.Source = iconSrc;
                        model.ShortcutImages.Add(img);
                        itemSp.Children.Add(img);
                    }
                    else
                    {
                        var iconBox = new Border
                        {
                            Width = 36,
                            Height = 36,
                            CornerRadius = new CornerRadius(8),
                            Background = new SolidColorBrush(Color.FromArgb(40, 91, 156, 246)),
                            BorderBrush = new SolidColorBrush(Color.FromArgb(80, 91, 156, 246)),
                            BorderThickness = new Thickness(1),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Margin = new Thickness(0, 0, 0, 3)
                        };
                        var letterTb = new TextBlock
                        {
                            Text = string.IsNullOrEmpty(sc.Name) ? "★" : sc.Name.Substring(0, 1).ToUpperInvariant(),
                            Foreground = new SolidColorBrush(Color.FromRgb(91, 156, 246)),
                            FontSize = 14,
                            FontWeight = FontWeights.Bold,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        iconBox.Child = letterTb;
                        itemSp.Children.Add(iconBox);
                    }

                    var nameTb = new TextBlock
                    {
                        Text = sc.Name,
                        Foreground = new SolidColorBrush(Color.FromRgb(200, 215, 235)),
                        FontSize = 8.5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextAlignment = TextAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 52
                    };

                    itemSp.Children.Add(nameTb);
                    itemsSp.Children.Add(itemSp);
                }

                scroll.Content = itemsSp;
                Grid.SetRow(scroll, 1);
                contentGrid.Children.Add(scroll);

                rootGrid.Children.Add(contentGrid);
                outer.Child = rootGrid;

                model.OuterBorder = outer;
                model.BackgroundBorder = bgBorder;
                model.TitleBarBorder = titleBar;
                model.AccentBar = accent;
                model.TitleText = titleTb;
                model.BtnLock = btnLock;
                model.BtnPin = btnPin;
                model.BtnCollapse = btnCollapse;
                model.BtnSettings = btnSettings;
                model.BtnDelete = btnDelete;

                _previewPanels.Add(model);
                LivePreviewPanelsHost.Children.Add(outer);
            }
        }

        private static FrameworkElement CreatePreviewButton(string icon, string? colorHex = null)
        {
            var tb = new TextBlock
            {
                Text = icon,
                FontSize = 10.5,
                Margin = new Thickness(3, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = colorHex != null && TryParseBrush(colorHex, out var b) ? b : new SolidColorBrush(Color.FromArgb(180, 255, 255, 255))
            };
            return tb;
        }

        private void LivePreview_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (sender is ScrollViewer sv)
            {
                if (e.Delta < 0) sv.LineRight();
                else sv.LineLeft();
                e.Handled = true;
            }
        }
    }
}
