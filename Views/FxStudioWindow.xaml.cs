using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using KUID.Views.FxRenderer;

namespace KUID.Views
{
    /// <summary>Creative editor for existing recipes and per-destination settings.</summary>
    public partial class FxStudioWindow : Window
    {
        private readonly FxRuntimeHostService? _host;
        private readonly DispatcherTimer _previewDebounce;
        private readonly List<DestinationOption> _destinations = new();
        private FxEffectSettings _draft = new();
        private FxInstanceId? _previewInstance;
        private FxLibrary.Entry? _selectedRecipe;
        private ListCollectionView? _recipeView;
        private bool _loading;
        private bool _loaded;
        private static string? _lastSelectedFenceId;
        private static bool _lastSelectedDesktop;

        public FxStudioWindow()
        {
            InitializeComponent();
            _host = (Application.Current as App)?.FxRuntimeHost;
            _previewDebounce = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(220)
            };
            _previewDebounce.Tick += PreviewDebounce_Tick;
            PreviewVisual.SizeChanged += PreviewVisual_SizeChanged;
            PreviewInteractionSurface.PreviewMouseMove += (_, e) => ForwardPreviewPointer(e, e.LeftButton == MouseButtonState.Pressed);
            PreviewInteractionSurface.PreviewMouseLeftButtonDown += (_, e) => ForwardPreviewPointer(e, pressed: true);
            PreviewInteractionSurface.PreviewMouseLeftButtonUp += (_, e) => ForwardPreviewPointer(e, pressed: false);
            PreviewInteractionSurface.MouseLeave += (_, _) =>
            {
                if (_host != null && !_host.IsDisposed && _previewInstance.HasValue)
                    _host.SetPointer(_previewInstance.Value, 0, 0, inside: false);
            };
            IsVisibleChanged += Window_IsVisibleChanged;
            StateChanged += Window_StateChanged;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            // Vista propia (no la compartida) para que el filtro de búsqueda no afecte a otras ventanas.
            _recipeView = new ListCollectionView(FxLibrary.Entries.ToList()) { Filter = RecipeFilter };
            RecipeList.ItemsSource = _recipeView;
            UpdateLibraryInfo();
            PopulateDestinations();
            SelectInitialDestination();
            if (FxLibrary.Entries.Count > 0 && RecipeList.SelectedIndex < 0)
                RecipeList.SelectedIndex = 0;
            _loading = false;
            _loaded = true;
            LoadDestinationDraft();
            QueuePreview();
            if (_host == null || _host.IsDisposed)
                StatusText.Text = "El host FX no está disponible; puedes editar, pero no ver la previa en vivo.";
        }

        private void PopulateDestinations()
        {
            _destinations.Clear();
            _destinations.Add(new DestinationOption("Desktop FX · escritorio", null));
            foreach (FencePanel panel in FenceManager.Instance.Fences.ToArray())
                _destinations.Add(new DestinationOption($"Panel FX · {panel.FenceTitle}", panel));
            DestinationCombo.ItemsSource = null;
            DestinationCombo.ItemsSource = _destinations;
        }

        private void SelectInitialDestination()
        {
            DestinationOption? destination = null;
            if (_lastSelectedDesktop)
                destination = _destinations.FirstOrDefault(option => option.Panel == null);
            else if (!string.IsNullOrWhiteSpace(_lastSelectedFenceId))
                destination = _destinations.FirstOrDefault(option => option.Panel?.FenceId == _lastSelectedFenceId);

            // On a fresh app session, show an active Fence configuration first so reopening Studio
            // does not appear to have lost a panel effect by defaulting to the unrelated Desktop FX target.
            destination ??= _destinations.FirstOrDefault(IsDestinationEnabled)
                ?? _destinations.FirstOrDefault(option => option.Panel != null)
                ?? _destinations.FirstOrDefault();
            DestinationCombo.SelectedItem = destination;
        }

        private static bool IsDestinationEnabled(DestinationOption option) => option.Panel == null
            ? GetDesktopConfiguration(FenceManager.Instance.Settings).Enabled
            : option.Panel.FxConfiguration.Enabled;

        private void DestinationCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_loaded || _loading) return;
            if (DestinationCombo.SelectedItem is DestinationOption target)
            {
                _lastSelectedDesktop = target.Panel == null;
                _lastSelectedFenceId = target.Panel?.FenceId;
            }
            LoadDestinationDraft();
            QueuePreview();
        }

        private void LoadDestinationDraft()
        {
            if (DestinationCombo.SelectedItem is not DestinationOption target) return;
            _draft = target.Panel == null
                ? GetDesktopConfiguration(FenceManager.Instance.Settings)
                : target.Panel.FxConfiguration.Copy();
            _draft.Sanitize();
            _loading = true;
            EnabledCheckBox.IsChecked = _draft.Enabled;
            IntensitySlider.Value = _draft.Intensity;
            SpeedSlider.Value = _draft.Speed;
            PaletteTextBox.Text = string.Join(", ", _draft.Colors);
            _selectedRecipe = FxLibrary.Entries.FirstOrDefault(entry => entry.Id == _draft.RecipeId);
            SearchBox.Text = string.Empty;   // sin filtro, para que la receta del destino siempre sea visible
            SearchHint.Visibility = Visibility.Visible;
            _recipeView?.Refresh();
            UpdateLibraryInfo();
            RecipeList.SelectedItem = _selectedRecipe ?? FxLibrary.Entries.FirstOrDefault();
            ScrollSelectedRecipeIntoView();
            UpdateRecipeHeader();
            UpdateValueLabels();
            _loading = false;
            StatusText.Text = target.Panel == null
                ? "Configuración global del escritorio · cambios pendientes de aplicar."
                : $"Ajustes independientes de {target.Panel.FenceTitle} · cambios pendientes de aplicar.";
        }

        private static FxEffectSettings GetDesktopConfiguration(AppSettings settings)
        {
            if (settings.DesktopFx != null) return settings.DesktopFx.Copy();
            return new FxEffectSettings
            {
                Enabled = settings.DesktopFxEnabled,
                RecipeId = settings.DesktopFxRecipeId,
                Intensity = settings.DesktopFxIntensity,
                Speed = settings.DesktopFxSpeed,
                Colors = settings.DesktopFxColors == null ? new() : new List<string>(settings.DesktopFxColors)
            };
        }

        private void RecipeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RecipeList.SelectedItem is not FxLibrary.Entry entry) return;
            _selectedRecipe = entry;
            UpdateRecipeHeader();
            if (_loaded && !_loading)
            {
                if (_draft.RecipeId != entry.Id)
                {
                    _draft.Enabled = true;
                    EnabledCheckBox.IsChecked = true;
                }
                _draft.RecipeId = entry.Id;
                MarkDraftChanged();
            }
        }

        // ── Búsqueda en la biblioteca ──────────────────────────────────────

        private bool RecipeFilter(object item)
        {
            if (item is not FxLibrary.Entry entry) return false;
            string query = Fold(SearchBox.Text);
            if (query.Length == 0) return true;
            return Fold(entry.Name + " " + entry.Description).Contains(query, StringComparison.Ordinal);
        }

        private static string Fold(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_recipeView == null) return;
            _recipeView.Refresh();
            UpdateLibraryInfo();
            RestoreRecipeSelection();
        }

        private void UpdateLibraryInfo()
        {
            if (_recipeView == null) return;
            int count = _recipeView.Count;
            LibraryCount.Text = count == 1 ? "1 efecto" : count + " efectos";
            EmptyLibraryText.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Al filtrar, la lista pierde la selección de lo que se oculta; la vuelve a marcar si sigue visible.</summary>
        private void RestoreRecipeSelection()
        {
            if (_selectedRecipe == null) return;
            bool was = _loading;
            _loading = true;
            try { RecipeList.SelectedItem = _selectedRecipe; }
            finally { _loading = was; }
        }

        private void ScrollSelectedRecipeIntoView()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (RecipeList.SelectedItem != null) RecipeList.ScrollIntoView(RecipeList.SelectedItem);
            }));
        }

        private void UpdateRecipeHeader()
        {
            if (_selectedRecipe == null)
            {
                RecipeTitle.Text = "Vista previa";
                RecipeDescription.Text = "Selecciona una receta para previsualizarla y personalizarla.";
                return;
            }
            RecipeTitle.Text = _selectedRecipe.Emoji + "  " + _selectedRecipe.Name;
            RecipeDescription.Text = string.IsNullOrWhiteSpace(_selectedRecipe.Description)
                ? "Receta de la biblioteca FX de KUID."
                : _selectedRecipe.Description;
        }

        private void SettingsChanged(object sender, RoutedEventArgs e)
        {
            if (_loaded && !_loading) MarkDraftChanged();
        }

        private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading) return;
            UpdateValueLabels();
            if (_loaded) MarkDraftChanged();
        }

        private void PaletteTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loaded && !_loading) MarkDraftChanged();
        }

        private void UpdateValueLabels()
        {
            if (IntensityValue == null || SpeedValue == null) return;
            IntensityValue.Text = IntensitySlider.Value.ToString("0.0", CultureInfo.CurrentCulture) + "×";
            SpeedValue.Text = SpeedSlider.Value.ToString("0.0", CultureInfo.CurrentCulture) + "×";
        }

        private void MarkDraftChanged()
        {
            ReadDraftControls();
            StatusText.Text = "Cambios sin aplicar · la vista previa usa una instancia temporal.";
            QueuePreview();
        }

        private void ReadDraftControls()
        {
            _draft.Enabled = EnabledCheckBox.IsChecked == true;
            _draft.Intensity = IntensitySlider.Value;
            _draft.Speed = SpeedSlider.Value;
            _draft.RecipeId = _selectedRecipe?.Id ?? _draft.RecipeId;
            _draft.Colors = PaletteTextBox.Text
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(color => color.Trim())
                .Where(color => color.Length > 0)
                .Take(8)
                .ToList();
            _draft.Sanitize();
        }

        private void QueuePreview()
        {
            if (!_loaded) return;
            _previewDebounce.Stop();
            _previewDebounce.Start();
        }

        private void PreviewDebounce_Tick(object? sender, EventArgs e)
        {
            _previewDebounce.Stop();
            RecreatePreview();
        }

        private void RecreatePreview()
        {
            ReleasePreviewInstance();
            if (_host == null || _host.IsDisposed || _selectedRecipe == null ||
                !FxLibrary.TryGetBuiltin(_selectedRecipe.Id, out FxRecipe definition))
                return;

            try
            {
                ReadDraftControls();
                FxEffectSettings previewSettings = _draft.Copy();
                previewSettings.Enabled = true; // The editor preview remains visible while editing a disabled target.
                previewSettings.RecipeId = _selectedRecipe.Id;
                FxRecipe variant = previewSettings.ApplyTo(definition);
                _previewInstance = _host.CreateInstance(variant);
                _host.FrameAdvanced += Host_FrameAdvanced;
                SynchronizePreviewSurface();
            }
            catch (Exception ex)
            {
                ReleasePreviewInstance();
                Logger.Warn("FX Studio: no se pudo preparar la vista previa.", ex);
                StatusText.Text = "No se pudo iniciar la vista previa de esta receta.";
            }
        }

        private void PreviewVisual_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_previewInstance.HasValue) SynchronizePreviewSurface();
        }

        private void Window_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_previewInstance.HasValue) SynchronizePreviewSurface();
        }

        private void Window_StateChanged(object? sender, EventArgs e)
        {
            if (_previewInstance.HasValue) SynchronizePreviewSurface();
        }

        private void SynchronizePreviewSurface()
        {
            if (_host == null || _host.IsDisposed || !_previewInstance.HasValue) return;
            if (!IsVisible || WindowState == WindowState.Minimized)
            {
                _host.SetPointer(_previewInstance.Value, 0, 0, inside: false);
                if (_host.TryGetSnapshot(_previewInstance.Value, out FxInstanceSnapshot? hidden) &&
                    hidden?.State == FxInstanceState.Running)
                    _host.PauseInstance(_previewInstance.Value, FxPauseReason.OwnerHidden);
                return;
            }
            FxSurfaceSize size = new(PreviewVisual.ActualWidth, PreviewVisual.ActualHeight);
            _host.ResizeInstance(_previewInstance.Value, size.IsValid ? size : FxSurfaceSize.Empty);
            if (!size.IsValid) return;

            if (_host.TryGetSnapshot(_previewInstance.Value, out FxInstanceSnapshot? snapshot) && snapshot != null)
            {
                if (snapshot.State == FxInstanceState.Created)
                    _host.StartInstance(_previewInstance.Value);
                else if (snapshot.State == FxInstanceState.Paused &&
                         (snapshot.PauseReasons & FxPauseReason.OwnerHidden) != 0)
                    _host.ResumeInstance(_previewInstance.Value, FxPauseReason.OwnerHidden);
            }
            RefreshPreviewFrame();
        }

        private void Host_FrameAdvanced() => RefreshPreviewFrame();

        private void ForwardPreviewPointer(MouseEventArgs e, bool pressed)
        {
            if (_host == null || _host.IsDisposed || !_previewInstance.HasValue) return;
            Point point = e.GetPosition(PreviewVisual);
            _host.SetPointer(_previewInstance.Value, point.X, point.Y, inside: true, pressed);
        }

        private void RefreshPreviewFrame()
        {
            if (_host == null || _host.IsDisposed || !_previewInstance.HasValue) return;
            try
            {
                if (_host.TryGetRenderFrame(_previewInstance.Value, out FxRenderFrame? frame) && frame != null)
                    PreviewVisual.SetFrames(new[] { frame });
            }
            catch (Exception ex) { Logger.Warn("FX Studio: error actualizando la vista previa.", ex); }
        }

        private void ReleasePreviewInstance()
        {
            if (_previewInstance.HasValue && _host != null && !_host.IsDisposed)
            {
                _host.FrameAdvanced -= Host_FrameAdvanced;
                try { _host.DestroyInstance(_previewInstance.Value); }
                catch (Exception ex) { Logger.Debug("FX Studio: no se pudo destruir la instancia temporal.", ex); }
            }
            _previewInstance = null;
            PreviewVisual.SetFrames(Array.Empty<FxRenderFrame>());
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            ReadDraftControls();
            if (_selectedRecipe == null || !FxLibrary.TryGetBuiltin(_selectedRecipe.Id, out _))
            {
                StatusText.Text = "Selecciona una receta disponible antes de aplicar.";
                return;
            }

            if (_previewDebounce.IsEnabled)
            {
                _previewDebounce.Stop();
                RecreatePreview();
            }

            if (DestinationCombo.SelectedItem is not DestinationOption target) return;
            if (target.Panel == null)
            {
                AppSettings settings = FenceManager.Instance.Settings;
                settings.DesktopFx = _draft.Copy();
                settings.DesktopFxEnabled = settings.DesktopFx.Enabled;
                settings.DesktopFxRecipeId = settings.DesktopFx.RecipeId;
                settings.DesktopFxIntensity = settings.DesktopFx.Intensity;
                settings.DesktopFxSpeed = settings.DesktopFx.Speed;
                settings.DesktopFxColors = new(settings.DesktopFx.Colors);
                (Application.Current as App)?.FxDesktopEffects?.ApplyConfiguration(settings);
                if (!FenceManager.Instance.SaveSettingsNow())
                {
                    StatusText.Text = "Desktop FX se aplicó en esta sesión, pero KUID no confirmó el guardado.";
                    return;
                }
            }
            else
            {
                if (!FenceManager.Instance.Fences.Contains(target.Panel) || !target.Panel.IsLoaded)
                {
                    StatusText.Text = "Ese Fence ya no está disponible. Selecciona otro destino.";
                    PopulateDestinations();
                    return;
                }
                if (!target.Panel.SetFxConfiguration(_draft))
                {
                    StatusText.Text = "No se pudo aplicar la configuración al Fence.";
                    return;
                }
                if (!FenceManager.Instance.SaveLayoutNow())
                {
                    StatusText.Text = "FX se aplicó en esta sesión, pero KUID no confirmó el guardado del layout.";
                    return;
                }
            }

            // La vista previa NO se pausa al aplicar: sigue en vivo para seguir ajustando el efecto.
            StatusText.Text = $"✓ Configuración aplicada a {target.Label}.";
        }

        private void DisableDestination_Click(object sender, RoutedEventArgs e)
        {
            if (DestinationCombo.SelectedItem is not DestinationOption target) return;

            // This is a destination operation, so act on its persisted settings instead of
            // the editor draft. Keep recipe and customization available for later reactivation.
            FxEffectSettings configuration;
            if (target.Panel == null)
            {
                AppSettings settings = FenceManager.Instance.Settings;
                configuration = GetDesktopConfiguration(settings);
                if (configuration.RecipeId.Length == 0)
                {
                    StatusText.Text = "El escritorio no tiene una receta FX asignada.";
                    return;
                }
                configuration.Enabled = false;
                configuration.Sanitize();
                settings.DesktopFx = configuration.Copy();
                settings.DesktopFxEnabled = false;
                settings.DesktopFxRecipeId = configuration.RecipeId;
                settings.DesktopFxIntensity = configuration.Intensity;
                settings.DesktopFxSpeed = configuration.Speed;
                settings.DesktopFxColors = new(configuration.Colors);
                (Application.Current as App)?.FxDesktopEffects?.ApplyConfiguration(settings);
                if (!FenceManager.Instance.SaveSettingsNow())
                {
                    StatusText.Text = "Desktop FX se desactivó en esta sesión, pero KUID no confirmó el guardado.";
                    return;
                }
            }
            else
            {
                if (!FenceManager.Instance.Fences.Contains(target.Panel) || !target.Panel.IsLoaded)
                {
                    StatusText.Text = "Ese Fence ya no está disponible.";
                    PopulateDestinations();
                    return;
                }
                configuration = target.Panel.FxConfiguration.Copy();
                if (configuration.RecipeId.Length == 0)
                {
                    StatusText.Text = "Ese Fence no tiene una receta FX asignada.";
                    return;
                }
                configuration.Enabled = false;
                if (!target.Panel.SetFxConfiguration(configuration))
                {
                    StatusText.Text = "No se pudo quitar FX de ese Fence.";
                    return;
                }
                if (!FenceManager.Instance.SaveLayoutNow())
                {
                    StatusText.Text = "FX se desactivó en esta sesión, pero KUID no confirmó el guardado del layout.";
                    return;
                }
            }

            LoadDestinationDraft();
            StatusText.Text = $"FX desactivado en {target.Label}. La receta y sus ajustes se conservaron.";
        }

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_Closed(object? sender, EventArgs e)
        {
            _previewDebounce.Stop();
            _previewDebounce.Tick -= PreviewDebounce_Tick;
            PreviewVisual.SizeChanged -= PreviewVisual_SizeChanged;
            IsVisibleChanged -= Window_IsVisibleChanged;
            StateChanged -= Window_StateChanged;
            ReleasePreviewInstance();
        }

        private sealed record DestinationOption(string Label, FencePanel? Panel)
        {
            public override string ToString() => Label;
        }
    }
}
