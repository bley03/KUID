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
        // ── Auto-save helper — persists and optionally propagates in real-time ─
        private void AutoSaveSettings()
        {
            if (_loading) return;
            FenceManager.Instance.SaveSettings();
            FenceManager.Instance.SaveLayout();  // always persist layout too
        }

        private void AutoSaveAndLiveApply()
        {
            if (_loading) return;
            AutoSaveSettings();
            ApplyColorsToAllFences();  // always apply — color changes should be instant
        }

        // ── Live color preview: apply colors to all open fences ───────────────
        private void ApplyColorsToAllFences()
        {
            TryParseBrush(TbBgColor.Text,     out var bgBrush);
            TryParseBrush(TbBorderColor.Text, out var borderBrush);
            TryParseBrush(TbTitleColor.Text,  out var titleBrush);

            foreach (var fence in FenceManager.Instance.Fences)
            {
                if (bgBrush     != null) fence.MainBorder.Background  = bgBrush;
                if (borderBrush != null) fence.MainBorder.BorderBrush = borderBrush;
                if (titleBrush  != null) fence.TitleBar.Background    = titleBrush;
                fence.RefreshBorderFx();   // el efecto de borde automático sigue el color del marco
                fence.ApplyColorFinish();
            }

            // Persist the new colors so they survive restarts
            FenceManager.Instance.SaveLayout();
        }

        // ── Apply title-bar button visibility to all open fences ─────────────
        private void ApplyButtonVisibilityToAllFences()
        {
            // Por el método del panel (no tocando sus botones): así el panel RECUERDA la preferencia
            // y no la pierde al mostrar/ocultar su barra de título.
            foreach (var fence in FenceManager.Instance.Fences)
            {
                fence.ApplyButtonVisibility(_s.ShowLockButton, _s.ShowPinButton, _s.ShowCollapseButton,
                                            _s.ShowSettingsButton, _s.ShowDeleteButton);
            }
        }

        // ── Title bar button visibility checkboxes ────────────────────────────
        private void CbTitleButton_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.ShowLockButton     = CbShowLockBtn.IsChecked     == true;
            _s.ShowPinButton      = CbShowPinBtn.IsChecked      == true;
            _s.ShowCollapseButton = CbShowCollapseBtn.IsChecked == true;
            _s.ShowSettingsButton = CbShowSettingsBtn.IsChecked == true;
            _s.ShowDeleteButton   = CbShowDeleteBtn.IsChecked   == true;
            ApplyButtonVisibilityToAllFences();
            AutoSaveSettings();
            UpdatePreviews();
        }

        // ── Herencia de estilo para paneles nuevos ────────────────────────────
        private void CbInheritStyle_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.InheritStyleForNewFences = CbInheritStyle.IsChecked == true;
            AutoSaveSettings();
        }

        // ── Live preview toggle ───────────────────────────────────────────────
        private void CbLivePreview_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _s.LiveColorPreview = CbLivePreview.IsChecked == true;
            AutoSaveSettings();
        }

        // ── System checkboxes ─────────────────────────────────────────────────
        private void CbStartWithWindows_Click(object sender, RoutedEventArgs e)
        {
            _s.StartWithWindows = CbStartWithWindows.IsChecked == true;
            FenceManager.Instance.SaveSettings();  // writes registry immediately
        }

        private void CbAutoSave_Click(object sender, RoutedEventArgs e)
        {
            _s.AutoSave = CbAutoSave.IsChecked == true;
            FenceManager.Instance.RestartAutoSave();
            AutoSaveSettings();
        }

        private void CbPeekEnabled_Click(object sender, RoutedEventArgs e)
        {
            _s.PeekEnabled = CbPeekEnabled.IsChecked == true;
            AutoSaveSettings();
        }

        private void CbEnableSnapping_Click(object sender, RoutedEventArgs e)
        {
            _s.EnableSnapping = CbEnableSnapping.IsChecked == true;
            AutoSaveSettings();
        }

        private void CbSnapScreenEdges_Click(object sender, RoutedEventArgs e)
        {
            _s.SnapToScreenEdges = CbSnapScreenEdges.IsChecked == true;
            AutoSaveSettings();
        }

        private void CbSnapScreenCenter_Click(object sender, RoutedEventArgs e)
        {
            _s.SnapToScreenCenter = CbSnapScreenCenter.IsChecked == true;
            AutoSaveSettings();   // ComputeSnap lee el ajuste en vivo: efecto inmediato en el siguiente arrastre
        }

        private void CbShowSnapGuides_Click(object sender, RoutedEventArgs e)
        {
            _s.ShowSnapGuides = CbShowSnapGuides.IsChecked == true;
            AutoSaveSettings();
        }

        // Se aplica mientras se escribe (valores válidos); LostFocus solo normaliza el texto.
        private void TbAutoSaveInterval_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loading) return;
            if (int.TryParse(TbAutoSaveInterval.Text, out int val) && val >= 5 && val <= 3600 && val != _s.AutoSaveInterval)
            {
                _s.AutoSaveInterval = val;
                FenceManager.Instance.RestartAutoSave();
                AutoSaveSettings();
            }
        }

        private void TbGridCols_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loading) return;
            if (int.TryParse(TbGridCols.Text, out int v) && v >= 1 && v <= 50 && v != _s.GridColumns)
            {
                _s.GridColumns = v;
                AutoSaveSettings();
            }
        }

        private void TbGridRows_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loading) return;
            if (int.TryParse(TbGridRows.Text, out int v) && v >= 1 && v <= 50 && v != _s.GridRows)
            {
                _s.GridRows = v;
                AutoSaveSettings();
            }
        }

        private void TbAutoSaveInterval_LostFocus(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TbAutoSaveInterval.Text, out int val) && val >= 5)
            {
                _s.AutoSaveInterval = val;
                FenceManager.Instance.RestartAutoSave();
            }
            else TbAutoSaveInterval.Text = _s.AutoSaveInterval.ToString();
            AutoSaveSettings();
        }

        private void SliderSnap_ValueChanged(object sender,
            RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbSnap == null) return;
            _s.SnapTolerance = SliderSnap.Value;
            TbSnap.Text = $"{SliderSnap.Value:0} px";
            AutoSaveSettings();
        }

        // ── Appearance ────────────────────────────────────────────────────────
        private void SliderOpacity_ValueChanged(object sender,
            RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || TbOpacity == null) return;
            double op = SliderOpacity.Value;
            TbOpacity.Text = $"{op * 100:0}%";

            if (TryParseColor(TbBgColor.Text, out var col))
            {
                col.A = ColorMath.ToAlpha(op);
                _s.DefaultBackground = ColorToHex(col);
                _loading = true;
                TbBgColor.Text = _s.DefaultBackground;
                _loading = false;
            }
            AutoSaveAndLiveApply();
        }

        private void TbBgColor_TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshColorFieldStates();
            if (_loading || BgPreview == null) return;
            if (TryParseBrush(TbBgColor.Text, out var br))
            {
                BgPreview.Background = br;
                _s.DefaultBackground = TbBgColor.Text;

                if (TryParseColor(TbBgColor.Text, out var col))
                {
                    _loading = true;
                    SliderOpacity.Value = col.A / 255.0;
                    TbOpacity.Text = $"{col.A / 255.0 * 100:0}%";
                    _loading = false;
                }
            }
            AutoSaveAndLiveApply();
        }

        private void TbBorderColor_TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshColorFieldStates();
            if (_loading || BorderPreview == null) return;
            if (TryParseBrush(TbBorderColor.Text, out var br))
            {
                BorderPreview.Background = br;
                _s.GlobalBorderColor = TbBorderColor.Text;
                RefreshFrameColorSwatch();   // si el marco sigue al borde, su muestra cambia con él
            }
            AutoSaveAndLiveApply();
        }

        private void TbTitleColor_TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshColorFieldStates();
            if (_loading || TitlePreview == null) return;
            if (TryParseBrush(TbTitleColor.Text, out var br))
            {
                TitlePreview.Background = br;
                _s.GlobalTitleColor = TbTitleColor.Text;
            }
            AutoSaveAndLiveApply();
        }

        // ── Color palette clicks ──────────────────────────────────────────────
        private void Palette_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is Border b && b.Tag is string hex)
            {
                // Elegir un color NO cambia la opacidad: las muestras traen su propio alfa (CC, E8, 99...)
                // y antes movían el deslizador cada vez.
                TbBgColor.Text = ColorMath.WithOpacity(hex, SliderOpacity.Value);
            }
        }

        private void PaletteBorder_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is Border b && b.Tag is string hex)
            {
                TbBorderColor.Text = hex;
            }
        }

        private void PaletteTitle_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is Border b && b.Tag is string hex)
            {
                TbTitleColor.Text = hex;
            }
        }

        // ── Quick themes ──────────────────────────────────────────────────────
        private void ApplyTheme(string bg, string border, string title)
        {
            // Un tema cambia COLORES, no la opacidad que el usuario fijó.
            bg = ColorMath.WithOpacity(bg, SliderOpacity.Value);

            _loading = true;
            TbBgColor.Text     = bg;
            TbBorderColor.Text = border;
            TbTitleColor.Text  = title;
            _loading = false;
            _s.DefaultBackground = bg;
            _s.GlobalBorderColor = border;
            _s.GlobalTitleColor  = title;
            UpdatePreviews();
            AutoSaveAndLiveApply();
        }

        private void Theme_Dark(object s,   RoutedEventArgs e) => ApplyTheme("#CC1E1E2E","#FF5A5A7A","#FF1A1A30");
        private void Theme_Blue(object s,   RoutedEventArgs e) => ApplyTheme("#CC0D1B3E","#FF5B9CF6","#FF0F1F4A");
        private void Theme_Green(object s,  RoutedEventArgs e) => ApplyTheme("#CC0D2B1E","#FF4EC9A0","#FF0F3020");
        private void Theme_Red(object s,    RoutedEventArgs e) => ApplyTheme("#CC2B0D0D","#FFF06060","#FF3A0F0F");
        private void Theme_Purple(object s, RoutedEventArgs e) => ApplyTheme("#CC1A0D2B","#FFA855F7","#FF200F38");
        private void Theme_Night(object s,  RoutedEventArgs e) => ApplyTheme("#E8060614","#FF3A6090","#FF080818");

        // ── Defaults ──────────────────────────────────────────────────────────
        private void CbDefaultMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _s.DefaultMode = CbDefaultMode.SelectedIndex switch
            {
                0 => FenceMode.Static,
                2 => FenceMode.Collapsed,
                _ => FenceMode.AutoRoll
            };
            AutoSaveSettings();
            ApplyBehaviorToAllFences();   // en tiempo real: no hace falta «Aplicar a Todos»
        }

        private void CbDefaultIconSize_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _s.DefaultIconSize = CbDefaultIconSize.SelectedIndex switch
            {
                0 => IconSize.Small,
                2 => IconSize.Large,
                _ => IconSize.Medium
            };
            AutoSaveSettings();
            ApplyBehaviorToAllFences();
            UpdatePreviews();
        }

        /// <summary>Propaga al instante el modo y el tamaño de iconos por defecto a todos los paneles abiertos.</summary>
        private void ApplyBehaviorToAllFences()
        {
            foreach (var fence in FenceManager.Instance.Fences)
            {
                try
                {
                    if (fence.IconSize != _s.DefaultIconSize)
                    {
                        fence.IconSize = _s.DefaultIconSize;
                        fence.ApplyIconSize();
                    }
                    if (fence.Mode != _s.DefaultMode)
                    {
                        fence.Mode = _s.DefaultMode;
                        fence.ApplyMode();
                    }
                }
                catch (System.Exception err) { Logger.Warn("No se pudo aplicar el comportamiento a un panel.", err); }
            }
            FenceManager.Instance.SaveLayout();
        }

        // ── Apply to all ──────────────────────────────────────────────────────
        private void ApplyToAllFences()
        {
            TryParseBrush(TbBgColor.Text,     out var bgBrush);
            TryParseBrush(TbBorderColor.Text, out var borderBrush);
            TryParseBrush(TbTitleColor.Text,  out var titleBrush);

            foreach (var fence in FenceManager.Instance.Fences)
            {
                fence.MainBorder.Background  = bgBrush!;
                fence.MainBorder.BorderBrush = borderBrush!;
                fence.TitleBar.Background    = titleBrush!;
                fence.RefreshBorderFx();
                fence.ApplyColorFinish();

                // La opacidad global es el alfa del COLOR DE FONDO (ya aplicado arriba). Antes se asignaba
                // además a fence.Opacity (la de TODA la ventana): se aplicaba dos veces (60 % x 60 % = 36 %)
                // y los iconos también se volvían transparentes. La opacidad de ventana de cada panel
                // se gestiona solo desde su propia configuración.
                fence.IconSize = _s.DefaultIconSize;
                fence.ApplyIconSize();
                fence.Mode = _s.DefaultMode;
                fence.ApplyMode();
            }
            FenceManager.Instance.SaveLayout();
        }

        private void BtnApplyAll_Click(object sender, RoutedEventArgs e)
        {
            ApplyToAllFences();
            MessageBox.Show(
                $"Configuración aplicada a {FenceManager.Instance.Fences.Count} panel(es) activo(s).",
                "KUID", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ── Storage ───────────────────────────────────────────────────────────
        private void BtnOpenDataFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string folder = System.IO.Path.GetDirectoryName(StorageService.LayoutFile)!;
                Process.Start("explorer.exe", folder);
            }
            catch (System.Exception err) { Logger.Warn("No se pudo abrir la carpeta de datos", err); }
        }

        private void BtnExportDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Title            = "Exportar diagnóstico de KUID",
                    FileName         = DiagnosticsService.DefaultFileName(),
                    Filter           = "Archivo ZIP (*.zip)|*.zip",
                    DefaultExt       = ".zip",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                };
                if (dlg.ShowDialog(this) != true) return;

                DiagnosticsService.ExportReport(dlg.FileName);
                Logger.Info("Diagnóstico exportado por el usuario.");
                MessageBox.Show("Diagnóstico guardado. Ya puedes enviar ese archivo.",
                    "KUID", MessageBoxButton.OK, MessageBoxImage.Information);
                Process.Start("explorer.exe", $"/select,\"{dlg.FileName}\"");
            }
            catch (System.Exception err)
            {
                Logger.Warn("No se pudo exportar el diagnóstico", err);
                MessageBox.Show($"No se pudo crear el diagnóstico:\n\n{err.Message}",
                    "KUID", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ── Grid settings ─────────────────────────────────────────────────────
        private void CbEnableGrid_Click(object sender, RoutedEventArgs e)
        {
            _s.EnableGrid = CbEnableGrid.IsChecked == true;
            AutoSaveSettings();
        }

        private void CbEnableAutoOrganize_Click(object sender, RoutedEventArgs e)
        {
            _s.EnableAutoOrganize = CbEnableAutoOrganize.IsChecked == true;
            AutoSaveSettings();
        }

        private void CbRule_Click(object sender, RoutedEventArgs e)
        {
            var rShortcuts = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Programas");
            if (rShortcuts != null) rShortcuts.Enabled = CbRuleShortcuts.IsChecked == true;
            var rImg = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Imágenes");
            if (rImg != null) rImg.Enabled = CbRuleImages.IsChecked == true;
            var rDoc = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Documentos");
            if (rDoc != null) rDoc.Enabled = CbRuleDocs.IsChecked == true;
            var rInst = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Instaladores");
            if (rInst != null) rInst.Enabled = CbRuleInstallers.IsChecked == true;
            var rComp = _s.OrganizingRules.FirstOrDefault(r => r.TargetFenceTitle == "Comprimidos");
            if (rComp != null) rComp.Enabled = CbRuleCompressed.IsChecked == true;
            AutoSaveSettings();
        }

        private void BtnOrganizeNow_Click(object sender, RoutedEventArgs e)
        {
            FenceManager.Instance.OrganizeDesktopNow();
        }

        private void TbGridCols_LostFocus(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TbGridCols.Text, out int v) && v >= 1 && v <= 50)
                _s.GridColumns = v;
            else
                TbGridCols.Text = _s.GridColumns.ToString();
            AutoSaveSettings();
        }

        private void TbGridRows_LostFocus(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TbGridRows.Text, out int v) && v >= 1 && v <= 50)
                _s.GridRows = v;
            else
                TbGridRows.Text = _s.GridRows.ToString();
            AutoSaveSettings();
        }

        // ── Footer ────────────────────────────────────────────────────────────
        // Los ajustes ya se guardan solos con cada cambio; este botón solo se asegura de que
        // lo último esté en disco antes de cerrar.
        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            FenceManager.Instance.SaveSettingsNow();
            Close();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        // Cierre por cualquier vía (X, Cerrar, Alt+F4): lo último queda en disco, sin esperar al temporizador.
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            try
            {
                FenceManager.Instance.SaveSettingsNow();
                FenceManager.Instance.SaveLayoutNow();
            }
            catch (System.Exception err) { Logger.Warn("No se pudo confirmar el guardado al cerrar Configuración.", err); }
        }

        // ── Color picker buttons ──────────────────────────────────────────────
        private void BgPreview_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
            => PickColor(TbBgColor);

        private void BorderPreview_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
            => PickColor(TbBorderColor);

        private void TitlePreview_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
            => PickColor(TbTitleColor);

        private void PickColor(TextBox target)
        {
            TryParseColor(target.Text, out var initial);
            var dlg = new ColorPickerDialog(initial) { Owner = this };
            dlg.ShowDialog();

            if (dlg.Confirmed)
            {
                // Asignar el texto dispara TextChanged -> AutoSaveAndLiveApply: aplica SOLO los colores a los
                // paneles y guarda. (Antes aquí se llamaba a ApplyToAllFences(), que además reaplica tamaño
                // de iconos y modo a todos los paneles: no debe ocurrir por elegir un color.)
                target.Text = ColorToHex(dlg.SelectedColor);
                UpdatePreviews();
            }
        }
    }
}
