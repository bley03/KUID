using KUID.Models;
using KUID.Services;
using FontAwesome.Sharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace KUID.Views
{
    public partial class FencePanel
    {
        // ── Skin de imagen ────────────────────────────────────────────────────
        public string SkinFile    { get; set; } = "";
        public string SkinMode    { get; set; } = "Stretch";
        public double SkinSlice   { get; set; } = 24;
        public double SkinOpacity { get; set; } = 1.0;
        public bool   SkinInFront { get; set; } = false;
        public double SkinZoom    { get; set; } = 1.0;
        public double SkinOffsetX { get; set; } = 0;
        public double SkinOffsetY { get; set; } = 0;
        public double SkinInset   { get; set; } = 0;
        public bool   SkinFlipH   { get; set; } = false;
        private SkinElement? _skinEl;
        private bool _skinAnimated;

        private void OnClosedStopSkin(object? sender, EventArgs e) => _skinEl?.StopAnimation();

        /// <summary>Pone, actualiza o quita la imagen de skin según SkinFile/SkinMode/SkinSlice/SkinOpacity/SkinInFront.</summary>
        public void ApplySkin()
        {
            try
            {
                if (MainBorder.Child is not System.Windows.Controls.Grid host) return;

                var src = SkinStore.Load(SkinFile);
                var anim = SkinStore.LoadAnimation(SkinFile, SkinStore.SkinsKind);   // GIF animado, si lo es
                if (src == null)
                {
                    if (_skinEl != null) { _skinEl.StopAnimation(); host.Children.Remove(_skinEl); _skinEl = null; }
                    _skinAnimated = false;
                    UpdateGlowEffect();
                    return;
                }

                if (_skinEl == null)
                {
                    _skinEl = new SkinElement();
                    host.Children.Add(_skinEl);
                    Closed -= OnClosedStopSkin;
                    Closed += OnClosedStopSkin;
                }

                string mode = FenceLook.NormSkinMode(SkinMode);
                double slice = FenceLook.ClampSkinSlice(SkinSlice), opacity = FenceLook.ClampSkinOpacity(SkinOpacity);
                _skinEl.SetAdjust(FenceLook.ClampSkinZoom(SkinZoom), FenceLook.ClampSkinOffset(SkinOffsetX),
                                  FenceLook.ClampSkinOffset(SkinOffsetY), FenceLook.ClampSkinInset(SkinInset), SkinFlipH);
                if (anim != null) _skinEl.ConfigureAnimation(anim, mode, slice, opacity);
                else _skinEl.Configure(src, mode, slice, opacity);

                // Un fondo animado repinta todo el panel en cada fotograma, igual que las partículas: mismas medidas de ahorro.
                _skinAnimated = anim != null;
                UpdateGlowEffect();
                Panel.SetZIndex(_skinEl, SkinInFront ? 50 : -50);   // detrás: bajo animación e iconos; delante: sobre todo
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo aplicar el skin del panel.", ex);
            }
        }

        private void MenuSkin_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Elegir skin (PNG con transparencia)",
                Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff"
            };
            if (dlg.ShowDialog(this) != true) return;

            string? name = SkinStore.Import(dlg.FileName);
            if (name == null)
            {
                MessageBox.Show(this, "No se pudo usar esa imagen (formato no válido, vacía o demasiado grande).",
                                "KUID", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SkinFile = name;
            ApplySkin();
            FenceManager.Instance.SaveLayout();
        }

        private void MenuSkinRemove_Click(object sender, RoutedEventArgs e)
        {
            SkinFile = "";
            ApplySkin();
            FenceManager.Instance.SaveLayout();
        }

        // Sin nombres bajo los iconos la celda no necesita el hueco de la etiqueta.
        private int LabelExtra => LabelMode == "Hidden" ? 4 : 16;
        private bool _cornerClipHooked;

        /// <summary>Aplica borde, esquinas, barra de título, alineación y etiquetas con los valores actuales del panel.</summary>
        public void ApplyLook(bool refreshIcons = true)
        {
            try
            {
                double bw = FenceLook.ClampBorder(PanelBorderWidth);
                double r  = FenceLook.ClampRadius(PanelCornerRadius);
                MainBorder.BorderThickness = new Thickness(bw);
                MainBorder.CornerRadius = new CornerRadius(r);
                double inner = Math.Max(0, r - bw);
                TitleBar.CornerRadius = new CornerRadius(inner, inner, 0, 0);

                if (!_cornerClipHooked)
                {
                    _cornerClipHooked = true;
                    MainBorder.SizeChanged += (_, _) => UpdateCornerClip();
                }
                UpdateCornerClip();

                TitleText.HorizontalAlignment = ToH(TitleAlign);
                var ta = FenceLook.NormH(TitleAlign) switch { "Center" => TextAlignment.Center, "Right" => TextAlignment.Right, _ => TextAlignment.Left };
                TitleText.TextAlignment = ta;
                TitleEdit.TextAlignment = ta;
                double fs = FenceLook.ClampTitleSize(TitleFontSize);
                TitleText.FontSize = fs;
                TitleEdit.FontSize = fs;
                FontWeight fw = ToWeight(TitleWeight);
                TitleText.FontWeight = fw;
                TitleEdit.FontWeight = fw;

                var titleFont = FontChoices.Resolve(TitleFont, "Bahnschrift, Segoe UI");
                TitleText.FontFamily = titleFont;
                TitleEdit.FontFamily = titleFont;

                // Los nombres de los iconos se repintan en RefreshUI: solo hace falta si la fuente cambió.
                string lf = FenceLook.NormFont(LabelFont);
                if (!string.Equals(lf, _appliedLabelFont, StringComparison.Ordinal)) { _appliedLabelFont = lf; refreshIcons = true; }

                string tc = AnimationThemes.NormalizeColor(TitleTextColor);
                TitleText.Foreground = tc.Length > 0
                    ? new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(tc))
                    : new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF));

                AccentBar.Visibility = ShowAccentBar && EffectiveFrame == FrameKind.None ? Visibility.Visible : Visibility.Hidden;   // Hidden conserva el ancho de la columna
                // Hidden: no se dibuja ni ocupa ancho, pero la rueda / el panning siguen desplazando el contenido.
                ContentScroll.VerticalScrollBarVisibility = ShowScrollBar ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;

                if (!_titleInsetHooked)
                {
                    _titleInsetHooked = true;
                    TitleButtonsHost.SizeChanged += (_, _) => UpdateTitleInset();
                }
                UpdateTitleInset();

                ApplyColorFinish();   // el radio de esquinas cambió: los acabados lo siguen
                if (refreshIcons) RefreshUI();
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo aplicar el aspecto del panel.", ex);
            }
        }

        /// <summary>Con esquinas redondeadas el contenido (barra de título, fondo de la animación) se recorta al mismo redondeo.</summary>
        private void UpdateCornerClip()
        {
            if (MainBorder.Child is not UIElement child) return;
            double bw = FenceLook.ClampBorder(PanelBorderWidth);
            double r = Math.Max(0, FenceLook.ClampRadius(PanelCornerRadius) - bw);
            double w = MainBorder.ActualWidth - 2 * bw, h = MainBorder.ActualHeight - 2 * bw;
            child.Clip = (r > 0.5 && w > 0 && h > 0) ? new RectangleGeometry(new Rect(0, 0, w, h), r, r) : null;
        }

        private bool _glowWanted = true;

        /// <summary>
        /// El brillo exterior (DropShadowEffect) envuelve TODO el panel: si hay partículas dentro, WPF recalcularía
        /// la sombra completa en cada fotograma (muy caro en ventanas con transparencia). Por eso solo se aplica
        /// cuando no hay animación de partículas en marcha.
        /// </summary>
        private void UpdateGlowEffect()
        {
            if (MainBorder.Parent is UIElement glowHost)
                glowHost.Effect = (_glowWanted && _fxOverlay == null && !_skinAnimated) ? PanelGlow : null;

            UpdateStaticCache();
        }

        /// <summary>
        /// Con partículas en marcha, WPF repinta en cada fotograma todo lo que toca la zona sucia: iconos, sombras y texto.
        /// Guardando el contenido (título + iconos) como textura en la GPU, cada fotograma solo la compone y pinta las partículas.
        /// Se cachea a la escala real de la pantalla (DPI), así que no pierde nitidez; sin partículas la caché se quita.
        /// </summary>
        private void UpdateStaticCache()
        {
            if (MainGrid == null) return;
            if (_fxOverlay != null || _skinAnimated)
            {
                double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
                MainGrid.CacheMode = new BitmapCache(scale) { SnapsToDevicePixels = true, EnableClearType = false };
            }
            else
            {
                MainGrid.CacheMode = null;
            }
        }

        public void ApplyPerformancePlan(PerformancePlan plan)
        {
            try
            {
                // Brillo exterior del panel (DropShadowEffect sobre el Grid raíz).
                _glowWanted = plan.VisualEffects;
                UpdateGlowEffect();

                // Animación temática: se retira al entrar en Gaming (sin efectos ambientales) y vuelve al salir.
                // En Ahorro sigue viva (a 30 fps y con menos partículas).
                if (!plan.AmbientFx)
                {
                    if (AnimationTheme != "none" && !_animPausedByPlan)
                    {
                        StopAnimation();
                        BeginAnimation(OpacityProperty, null);   // la animación «pulse» anima la opacidad de la ventana
                        _animPausedByPlan = true;
                    }
                }
                else if (_animPausedByPlan)
                {
                    _animPausedByPlan = false;
                    ApplyAnimation(AnimationTheme);
                }

                SetLivePortalRefresh(plan.LivePortalRefresh);
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo aplicar el perfil de rendimiento a un panel.", ex);
            }
        }
    }
}
