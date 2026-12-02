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
        // ── Rendimiento y Gaming (Fase 5) ──────────────────────────────────────
        private void LoadPerformanceSettings()
        {
            PerformanceProfile p = PerformancePolicy.Sanitize(_s.PerformanceProfile);
            RbPerfBalanced.IsChecked = p == PerformanceProfile.Balanced;
            RbPerfGaming.IsChecked   = p == PerformanceProfile.Gaming;
            RbPerfSaver.IsChecked    = p == PerformanceProfile.PowerSaver;

            CbAutoGaming.IsChecked       = _s.AutoGamingMode;
            CbGamingFullscreen.IsChecked = _s.GamingDetectFullscreen;

            TbGamingProcesses.Text = string.Join(Environment.NewLine, _s.GamingProcesses ?? new System.Collections.Generic.List<string>());
            TbGamingIgnored.Text   = string.Join(Environment.NewLine, _s.GamingIgnoredProcesses ?? new System.Collections.Generic.List<string>());
            UpdatePerfStatus();
        }

        // La cifra de RAM se actualiza sola mientras la página de Rendimiento está a la vista.
        private System.Windows.Threading.DispatcherTimer? _perfLiveTimer;

        private void InitPerfLiveRefresh()
        {
            _perfLiveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _perfLiveTimer.Tick += (_, _) => { if (PagePerformance.IsVisible) UpdatePerfStatus(); };
            PagePerformance.IsVisibleChanged += (_, _) =>
            {
                if (PagePerformance.IsVisible) { UpdatePerfStatus(); _perfLiveTimer.Start(); }
                else _perfLiveTimer.Stop();
            };
            Closed += (_, _) => { _perfLiveTimer?.Stop(); _perfLiveTimer = null; };
        }

        private void UpdatePerfStatus()
        {
            TxtPerfStatus.Text = PerformanceCoordinator.Instance.DescribeStatus(_s);

            // Cifras reales: RAM privada en uso (la misma que el Administrador de tareas) y capas de partículas en marcha.
            TxtPerfRam.Text = $"{ProcessMemory.PrivateWorkingSetMb():0.0} MB";

            int running = ParticleOverlay.RunningCount, asleep = ParticleOverlay.SleepingCount;
            TxtPerfFx.Text = running <= 0 ? "Ninguna"
                : asleep > 0 ? $"{running - asleep} de {running} ({asleep} en reposo)"
                : $"{running}";
        }

        private void CbEnergySaver_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.AnimationIdleSleep = CbEnergySaver.IsChecked == true;
            foreach (var fence in FenceManager.Instance.Fences) fence.ApplyEnergySaver();
            AutoSaveSettings();
            UpdatePerfStatus();
        }

        private void CbFpsCap_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _s.AnimationFpsCap = CbFpsCap.SelectedIndex == 1 ? 30 : 0;
            FxThrottle.ApplyFpsCap(_s.AnimationFpsCap);   // efecto inmediato en las capas en marcha
            (Application.Current as App)?.FxPanelEffects?.ApplyFpsCap(_s.AnimationFpsCap);   // y en los efectos del motor FX
            AutoSaveSettings();
        }

        // ── Comportamiento: visibilidad en reposo ────────────────────────────
        private void CbRestMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _s.RestMode = RestModes.Norm(TagOf(CbRestMode, RestModes.Normal));
            foreach (var fence in FenceManager.Instance.Fences) fence.ApplyRestMode();
            AutoSaveSettings();
        }

        private void SliderGhost_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbGhost == null) return;
            _s.GhostRestOpacity = RestModes.ClampGhost(SliderGhost.Value / 100.0);
            TbGhost.Text = SliderGhost.Value < 1 ? "Invisible" : $"{SliderGhost.Value:0} %";
            foreach (var fence in FenceManager.Instance.Fences) fence.ApplyRestMode();
            AutoSaveSettings();
        }

        private void SliderGhostDelay_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbGhostDelay == null) return;
            _s.GhostDelaySeconds = RestModes.ClampRestDelay(Math.Round(SliderGhostDelay.Value, 1));
            TbGhostDelay.Text = RestModes.DelayText(_s.GhostDelaySeconds);
            AutoSaveSettings();   // se lee cada vez que el ratón sale del panel: efecto inmediato
        }

        // ── Iconos: animaciones y globo de ruta ──────────────────────────────
        private void CbIconHoverAnim_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _s.IconHoverAnim = IconAnimationModes.NormHover(TagOf(CbIconHoverAnim, "Zoom"));
            AutoSaveSettings();   // se lee en cada hover: efecto inmediato
        }

        private void CbIconLaunchAnim_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _s.IconLaunchAnim = IconAnimationModes.NormLaunch(TagOf(CbIconLaunchAnim, "Pulse"));
            AutoSaveSettings();
        }

        private void CbIconTooltip_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _s.IconTooltipMode = IconTooltipModes.Resolve(TagOf(CbIconTooltip, "Path"), null);
            _s.ShowPathTooltip = null;   // el ajuste antiguo ya no interviene
            AutoSaveSettings();
        }

        // ── Atajo de Peek: captura de la combinación ─────────────────────────
        private bool _capturingPeek;

        private void BtnPeekChange_Click(object sender, RoutedEventArgs e)
        {
            if (_capturingPeek) { EndPeekCapture(null); return; }   // segundo clic = cancelar
            _capturingPeek = true;
            BtnPeekChange.Content = "Cancelar";
            TbPeekHotkey.Text = "Pulsa la nueva combinación…";
            PreviewKeyDown -= OnPeekCaptureKey;
            PreviewKeyDown += OnPeekCaptureKey;
        }

        private void BtnPeekReset_Click(object sender, RoutedEventArgs e)
        {
            if (_capturingPeek) EndPeekCapture(null);
            ApplyPeekHotkey(PeekHotkey.Default);
        }

        private void CbPeekToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.PeekToggle = CbPeekToggle.IsChecked == true;
            PeekService.Instance.RefreshHotkey();
            AutoSaveSettings();
        }

        private void OnPeekCaptureKey(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (!_capturingPeek) return;
            e.Handled = true;

            var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            if (key == System.Windows.Input.Key.Escape) { EndPeekCapture(null); return; }

            var mods = System.Windows.Input.Keyboard.Modifiers;
            bool ctrl  = (mods & System.Windows.Input.ModifierKeys.Control) != 0;
            bool alt   = (mods & System.Windows.Input.ModifierKeys.Alt) != 0;
            bool shift = (mods & System.Windows.Input.ModifierKeys.Shift) != 0;
            bool win   = (mods & System.Windows.Input.ModifierKeys.Windows) != 0;

            string? token = PeekTokenFromKey(key);
            if (token == null)
            {
                // Solo se pulsó un modificador (o una tecla no admitida): se enseña lo que llevas y se sigue esperando.
                string held = new PeekHotkey(ctrl, alt, shift, win, "").Display().TrimEnd(' ', '+');
                bool isModifier = key is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl
                    or System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt
                    or System.Windows.Input.Key.LeftShift or System.Windows.Input.Key.RightShift
                    or System.Windows.Input.Key.LWin or System.Windows.Input.Key.RWin;
                TbPeekHotkey.Text = isModifier
                    ? (held.Length > 0 ? held + " + …" : "Pulsa la nueva combinación…")
                    : "Tecla no admitida: usa letras, números, F1–F12 o Espacio";
                return;
            }

            var hotkey = new PeekHotkey(ctrl, alt, shift, win, token);
            if (!hotkey.HasModifier)
            {
                TbPeekHotkey.Text = "Añade Ctrl, Alt, Shift o Win a la tecla";
                return;
            }
            EndPeekCapture(hotkey);
        }

        private void EndPeekCapture(PeekHotkey? chosen)
        {
            _capturingPeek = false;
            PreviewKeyDown -= OnPeekCaptureKey;
            BtnPeekChange.Content = "Cambiar atajo…";
            if (chosen.HasValue) ApplyPeekHotkey(chosen.Value);
            else TbPeekHotkey.Text = PeekHotkey.ResolveOrDefault(_s.PeekHotkey).Display();
        }

        private void ApplyPeekHotkey(PeekHotkey hotkey)
        {
            _s.PeekHotkey = hotkey.Format();
            TbPeekHotkey.Text = hotkey.Display();
            PeekService.Instance.RefreshHotkey();
            AutoSaveSettings();
        }

        private static string? PeekTokenFromKey(System.Windows.Input.Key key)
        {
            if (key >= System.Windows.Input.Key.A && key <= System.Windows.Input.Key.Z)
                return ((char)('A' + (key - System.Windows.Input.Key.A))).ToString();
            if (key >= System.Windows.Input.Key.D0 && key <= System.Windows.Input.Key.D9)
                return ((char)('0' + (key - System.Windows.Input.Key.D0))).ToString();
            if (key >= System.Windows.Input.Key.F1 && key <= System.Windows.Input.Key.F12)
                return "F" + (key - System.Windows.Input.Key.F1 + 1);
            return key switch
            {
                System.Windows.Input.Key.Space    => "Space",
                System.Windows.Input.Key.OemTilde => "Backtick",
                _ => null
            };
        }

        private void CbShowSplash_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.ShowSplash = CbShowSplash.IsChecked == true;
            AutoSaveSettings();
        }

        private void BtnShowGuide_Click(object sender, RoutedEventArgs e) => OnboardingWindow.ShowGuide();

        private void CbAutoHideTitleButtons_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.AutoHideTitleButtons = CbAutoHideTitleButtons.IsChecked == true;
            foreach (var fence in FenceManager.Instance.Fences) fence.ApplyTitleButtonsAutoHide();
            AutoSaveSettings();
        }

        /// <summary>
        /// La muestra enseña SIEMPRE el color que de verdad lleva el marco (antes, en Auto, quedaba vacía y parecía deshabilitada):
        /// el elegido, el del borde de Apariencia, o el propio del estilo.
        /// </summary>
        private void RefreshFrameColorSwatch()
        {
            if (FrameColorSwatch == null || TbBorderColor == null || CbPanelFrame == null) return;
            Color shown;
            string tip;
            try
            {
                var kind = FrameKinds.Parse(_s.PanelFrameStyle);
                if (!string.IsNullOrWhiteSpace(_s.PanelFrameColor))
                {
                    shown = (Color)ColorConverter.ConvertFromString(_s.PanelFrameColor);
                    tip = "Color elegido · clic para cambiarlo";
                }
                else if (_s.PanelFrameFollowBorder || kind == FrameKind.Hud)
                {
                    shown = TryParseColor(TbBorderColor.Text, out var border) ? border : FrameKinds.Palette(FrameKind.Hud);
                    tip = "Sigue el color del borde (Apariencia) · clic para elegir otro";
                }
                else
                {
                    shown = FrameKinds.Palette(kind);
                    tip = "Auto: color propio del estilo · clic para elegir otro";
                }
                shown.A = 0xFF;
                FrameColorSwatch.Background = new SolidColorBrush(shown);
                FrameColorSwatch.ToolTip = tip;
            }
            catch { FrameColorSwatch.Background = Brushes.Transparent; }
        }

        private void FrameColorSwatch_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            Color initial = Color.FromRgb(0x4F, 0xD8, 0xFF);
            try { if (!string.IsNullOrWhiteSpace(_s.PanelFrameColor)) initial = (Color)ColorConverter.ConvertFromString(_s.PanelFrameColor); } catch { }
            var dlg = new ColorPickerDialog(initial) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;
            var c = dlg.SelectedColor;
            _s.PanelFrameColor = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            SetFrameFollowBorder(false);   // un color elegido a mano manda sobre «seguir el borde»
            RefreshFrameColorSwatch();
            ApplyFrameColorToFences();
        }

        private void BtnFrameColorAuto_Click(object sender, RoutedEventArgs e)
        {
            _s.PanelFrameColor = "";
            SetFrameFollowBorder(false);   // Auto = el color propio del estilo
            RefreshFrameColorSwatch();
            ApplyFrameColorToFences();
        }

        private void CbFrameFollowBorder_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            bool follow = CbFrameFollowBorder.IsChecked == true;
            _s.PanelFrameFollowBorder = follow;
            if (follow) _s.PanelFrameColor = "";   // seguir el borde y fijar un color a la vez no tiene sentido
            RefreshFrameColorSwatch();
            ApplyFrameColorToFences();
        }

        private void SetFrameFollowBorder(bool value)
        {
            _s.PanelFrameFollowBorder = value;
            bool prev = _loading;
            _loading = true;
            if (CbFrameFollowBorder != null) CbFrameFollowBorder.IsChecked = value;
            _loading = prev;
        }

        /// <summary>El color elegido aquí manda sobre el de cada panel: se quitan los colores propios y se redibuja.</summary>
        private void ApplyFrameColorToFences()
        {
            foreach (var fence in FenceManager.Instance.Fences) fence.ResetFrameColor();
            AutoSaveSettings();
            FenceManager.Instance.SaveLayout();
        }

        private void CbPushPanels_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.PushPanelsOnExpand = CbPushPanels.IsChecked == true;
            AutoSaveSettings();
        }

        private void CbTitleIconStyle_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (CbTitleIconStyle.SelectedItem is not ComboBoxItem it) return;
            _s.TitleIconStyle = TitleIconSets.Norm(it.Tag?.ToString());
            RefreshTitleIconPreview();
            foreach (var fence in FenceManager.Instance.Fences) fence.ApplyTitleIconStyle();
            AutoSaveSettings();
        }

        private void CbPanelFrame_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (CbPanelFrame.SelectedItem is not ComboBoxItem it) return;
            _s.PanelFrameStyle = FrameKinds.All[(int)FrameKinds.Parse(it.Tag?.ToString())];
            foreach (var fence in FenceManager.Instance.Fences) fence.ApplyPanelFrame();
            RefreshFrameColorSwatch();   // el «Auto» enseña el color propio del estilo nuevo
            AutoSaveSettings();
        }

        /// <summary>Muestra los cinco botones de la barra con el estilo elegido.</summary>
        private void RefreshTitleIconPreview()
        {
            if (PnlTitleIconPreview == null) return;
            string st = TitleIconSets.Norm(_s.TitleIconStyle);
            PnlTitleIconPreview.Children.Clear();
            var roles = new (TitleIconRole Role, bool On)[]
            {
                (TitleIconRole.Lock, true), (TitleIconRole.Pin, true), (TitleIconRole.Collapse, false),
                (TitleIconRole.Settings, false), (TitleIconRole.Delete, false)
            };
            foreach (var (role, on) in roles)
                PnlTitleIconPreview.Children.Add(new Border
                {
                    Width = 30, Height = 26, Margin = new Thickness(2, 0, 2, 0),
                    Child = new ContentControl { Content = TitleIconSets.Build(role, st, on),
                                                 HorizontalAlignment = HorizontalAlignment.Center,
                                                 VerticalAlignment = VerticalAlignment.Center }
                });
        }

        /// <summary>Guarda el ajuste y reevalúa el plan al instante.</summary>
        private void ApplyPerformanceChange()
        {
            FenceManager.Instance.SaveSettings();
            PerformanceCoordinator.Instance.Refresh();
            UpdatePerfStatus();
        }

        private void RbPerf_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.PerformanceProfile =
                sender == RbPerfGaming ? PerformanceProfile.Gaming
                : sender == RbPerfSaver ? PerformanceProfile.PowerSaver
                : PerformanceProfile.Balanced;
            ApplyPerformanceChange();
        }

        private void CbAutoGaming_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.AutoGamingMode = CbAutoGaming.IsChecked == true;
            ApplyPerformanceChange();
        }

        private void CbGamingFullscreen_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.GamingDetectFullscreen = CbGamingFullscreen.IsChecked == true;
            ApplyPerformanceChange();
        }

        private void TbGamingLists_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.GamingProcesses        = ParseProcessList(TbGamingProcesses.Text);
            _s.GamingIgnoredProcesses = ParseProcessList(TbGamingIgnored.Text);
            ApplyPerformanceChange();
        }

        /// <summary>Texto libre (una entrada por línea, o separadas por coma/punto y coma) → nombres normalizados sin repetidos.</summary>
        private static System.Collections.Generic.List<string> ParseProcessList(string? text) =>
            (text ?? string.Empty)
                .Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(ProcessNames.Normalize)
                .Where(n => n.Length > 0)
                .Distinct()
                .ToList();
    }
}
