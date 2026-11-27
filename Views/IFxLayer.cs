using System.Windows;

namespace KUID.Views
{
    /// <summary>
    /// Lo que el panel necesita de cualquier capa de efectos, sea del motor antiguo (<see cref="ParticleOverlay"/>) o del v2
    /// (<see cref="FxOverlay"/>): ponerla, pausarla, dormirla por inactividad y quitarla.
    /// </summary>
    internal interface IFxLayer
    {
        UIElement Visual { get; }

        /// <summary>true = va detrás de los iconos y el título (fondos); false = por encima.</summary>
        bool Behind { get; }

        void Stop();
        void SetEnergySaver(bool on);
        void Poke();
        void Suspend(bool on);
    }
}
