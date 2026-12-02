using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KUID.Services;

namespace KUID.Views
{
    public partial class FencePanel
    {
        private HudFrame? _hudFrame;
        private bool _hudClipHooked;
        private string _frameStyle = "";   // "" = usar el estilo global de Configuración → Aspecto
        private string _frameColor = "";   // "" = color propio del estilo · "#RRGGBB" = elegido por el usuario

        /// <summary>Marco propio de este panel: "" (el global), None, Hud, Neon, Red, Violet, Minimal o Glass.</summary>
        public string FrameStyle
        {
            get => _frameStyle;
            set { _frameStyle = FrameKinds.Norm(value); if (IsLoaded) ApplyPanelFrame(); }
        }

        private FrameKind EffectiveFrame => FrameKinds.Parse(
            string.IsNullOrWhiteSpace(_frameStyle) ? FenceManager.Instance.Settings.PanelFrameStyle : _frameStyle);

        /// <summary>Espacio que el marco reserva a la izquierda de la barra de título (para la «K»).</summary>
        private double FrameLeftReserve => EffectiveFrame == FrameKind.None ? 0 : FrameKinds.LeftReserve;

        /// <summary>Activa, cambia o quita el marco según el panel y Configuración → Aspecto.</summary>
        public void ApplyPanelFrame()
        {
            var kind = EffectiveFrame;
            if (kind != FrameKind.None)
            {
                if (_hudFrame == null && MainBorder.Parent is Grid host)
                {
                    _hudFrame = new HudFrame();
                    Panel.SetZIndex(_hudFrame, 50);
                    host.Children.Add(_hudFrame);
                }
                if (!_hudClipHooked) { MainBorder.SizeChanged += (_, _) => UpdateHudClip(); _hudClipHooked = true; }
                if (_hudFrame != null) { _hudFrame.Kind = kind; _hudFrame.Visibility = Visibility.Visible; }
                AccentBar.Visibility = Visibility.Hidden;   // la «K» ocupa su lugar
                RefreshHudColor();
                UpdateHudClip();
            }
            else
            {
                if (_hudFrame != null) _hudFrame.Visibility = Visibility.Collapsed;
                MainBorder.Clip = null;
                AccentBar.Visibility = ShowAccentBar ? Visibility.Visible : Visibility.Hidden;
            }
            UpdateTitleInset();
            SyncFrameWithRestState();
            ApplyColorFinish();   // el halo toma el color del marco
        }

        /// <summary>Un marco recién creado o cambiado en pleno reposo Fantasma nace ya atenuado (no a opacidad 1).</summary>
        private void SyncFrameWithRestState()
        {
            if (_hudFrame == null) return;
            _hudFrame.BeginAnimation(UIElement.OpacityProperty, null);
            bool resting = CurrentRestMode == RestModes.Ghost && !_restRevealed;
            _hudFrame.Opacity = resting ? RestModes.ClampGhost(FenceManager.Instance.Settings.GhostRestOpacity) : 1.0;
        }

        private void UpdateHudClip()
        {
            if (_hudFrame == null || _hudFrame.Visibility != Visibility.Visible) return;
            double w = MainBorder.ActualWidth, h = MainBorder.ActualHeight;
            MainBorder.Clip = (w < 60 || h < 24) ? null : HudFrame.Outline(_hudFrame.Kind, w, h, 0);
        }

        private void RefreshHudColor()
        {
            if (_hudFrame == null) return;
            var kind = EffectiveFrame;
            if (TryParseFrameColor(_frameColor, out var custom) ||
                TryParseFrameColor(FenceManager.Instance.Settings.PanelFrameColor, out custom))
            {
                _hudFrame.Accent = custom;
            }
            else if (kind == FrameKind.Hud || FenceManager.Instance.Settings.PanelFrameFollowBorder)
            {
                // El HUD siempre sigue el borde; el resto de estilos solo si se activó «Usar el color del borde».
                Color c = MainBorder.BorderBrush is SolidColorBrush b ? b.Color : _accentColor;
                double luma = 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                if (luma < 70) c = _accentColor;
                c.A = 0xFF;
                _hudFrame.Accent = c;
            }
            else
            {
                _hudFrame.Accent = FrameKinds.Palette(kind);
            }
        }

        private static bool TryParseFrameColor(string? hex, out Color color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(hex)) return false;
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                c.A = 0xFF;
                color = c;
                return true;
            }
            catch { return false; }
        }

        private Color CurrentFrameColor()
        {
            if (TryParseFrameColor(_frameColor, out var c) ||
                TryParseFrameColor(FenceManager.Instance.Settings.PanelFrameColor, out c)) return c;
            return _hudFrame?.Accent ?? FrameKinds.Palette(EffectiveFrame);
        }

        private void MenuFrameColor_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ColorPickerDialog(CurrentFrameColor()) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;
            var c = dlg.SelectedColor;
            _frameColor = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            // Si el panel no tenía marco, se le pone el HUD para que el color se vea.
            if (EffectiveFrame == FrameKind.None) _frameStyle = "Hud";
            ApplyPanelFrame();
            FenceManager.Instance.SaveLayout();
        }

        /// <summary>Quita el color propio del panel (usa el global o el del estilo). Lo llama Configuración.</summary>
        public void ResetFrameColor()
        {
            _frameColor = "";
            ApplyPanelFrame();
        }

        private void MenuFrameColorReset_Click(object sender, RoutedEventArgs e)
        {
            _frameColor = "";
            ApplyPanelFrame();
            FenceManager.Instance.SaveLayout();
        }

        private void MenuFrame_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem mi) return;
            FrameStyle = mi.Tag?.ToString() ?? "";
            FenceManager.Instance.SaveLayout();
        }
    }
}
