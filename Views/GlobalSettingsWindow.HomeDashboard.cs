using KUID.Models;
using KUID.Services;
using System.Windows;
using System.Windows.Controls;

namespace KUID.Views
{
    // Fase C: Inicio como panel de control (ajustes rápidos) y vista previa compartida entre Apariencia y Efectos.
    public partial class GlobalSettingsWindow
    {
        private bool _syncingHome;

        /// <summary>Lleva a los controles de Inicio el estado real de los ajustes (sin disparar cambios).</summary>
        private void RefreshHomeQuick()
        {
            if (HomePerfBalanced == null || HomePerfSaver == null || HomePerfGaming == null ||
                HomeQuickPeek == null || HomeQuickEnergy == null) return;

            _syncingHome = true;
            try
            {
                PerformanceProfile p = PerformancePolicy.Sanitize(_s.PerformanceProfile);
                HomePerfBalanced.IsChecked = p == PerformanceProfile.Balanced;
                HomePerfSaver.IsChecked    = p == PerformanceProfile.PowerSaver;
                HomePerfGaming.IsChecked   = p == PerformanceProfile.Gaming;
                HomeQuickPeek.IsChecked    = _s.PeekEnabled;
                HomeQuickEnergy.IsChecked  = _s.AnimationIdleSleep;
            }
            finally { _syncingHome = false; }
        }

        // Los controles de Inicio no duplican lógica: reenvían al control "de verdad" de su página,
        // que ya sabe aplicar y guardar el cambio.
        private void HomePerf_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncingHome || _loading || sender is not RadioButton rb || rb.IsChecked != true) return;
            RadioButton target = rb == HomePerfGaming ? RbPerfGaming
                               : rb == HomePerfSaver  ? RbPerfSaver
                               : RbPerfBalanced;
            target.IsChecked = true;   // dispara RbPerf_Checked
        }

        private void HomeQuickPeek_Click(object sender, RoutedEventArgs e)
        {
            if (_syncingHome || _loading) return;
            CbPeekEnabled.IsChecked = HomeQuickPeek.IsChecked;
            CbBehavior_Click(CbPeekEnabled, e);
        }

        private void HomeQuickEnergy_Click(object sender, RoutedEventArgs e)
        {
            if (_syncingHome || _loading) return;
            CbEnergySaver.IsChecked = HomeQuickEnergy.IsChecked;
            CbEnergySaver_Click(CbEnergySaver, e);
        }

        /// <summary>La vista previa en vivo se muestra en Apariencia y en Efectos (en Efectos se oculta con la pestaña Tienda).</summary>
        private void MoveLivePreview(Panel target, int index)
        {
            if (LivePreviewCard == null) return;
            if (LivePreviewCard.Parent is Panel old)
            {
                if (!ReferenceEquals(old, target)) old.Children.Remove(LivePreviewCard);
                else return;
            }
            target.Children.Insert(System.Math.Min(index, target.Children.Count), LivePreviewCard);
            LivePreviewCard.Visibility = ReferenceEquals(target, PageEffects) && RbEffTabStore?.IsChecked == true
                ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
