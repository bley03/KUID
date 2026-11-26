namespace KUID.Views
{
    /// <summary>
    /// Cualquier ventana de KUID que contiene accesos directos y puede ser origen o destino de un arrastre
    /// (paneles y grupos de pestañas). Permite MOVER un acceso entre contenedores de distinto tipo sin
    /// duplicarlo: el destino lo añade y le pide al origen que lo quite.
    /// </summary>
    internal interface IShortcutContainer
    {
        /// <summary>true si es un portal de carpeta: su contenido refleja una carpeta real y nunca se "mueve" de él.</summary>
        bool IsFolderPortal { get; }

        /// <summary>Quita un acceso por su ruta (no guarda el layout: lo hace quien orquesta la operación).</summary>
        bool RemoveShortcutByPath(string path);
    }
}
