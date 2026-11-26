namespace KUID.Models
{
    /// <summary>
    /// Perfil de rendimiento elegido por el usuario (Fase 5).
    ///  • Balanced   — comportamiento normal; con «Gaming automático» sube solo a Gaming al detectar un juego.
    ///  • Gaming     — siempre en modo juego: sin animaciones ni efectos, sin vigilancia en segundo plano.
    ///  • PowerSaver — sin animaciones ni efectos y sin comprobaciones de red; la funcionalidad sigue completa.
    /// </summary>
    public enum PerformanceProfile
    {
        Balanced   = 0,
        Gaming     = 1,
        PowerSaver = 2
    }
}
