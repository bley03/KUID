namespace KUID.Services
{
    /// <summary>
    /// Interruptor único del sistema de mods de usuario (carpeta Mods, archivos .kuid / .kuidfx).
    /// Está apagado por ahora. La tienda NO depende de él: sus efectos viven en <see cref="StoreState"/>.
    /// </summary>
    public static class ModsFeature
    {
        public static bool Enabled { get; } = false;
    }
}
