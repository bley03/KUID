using System;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace KUID.Services
{
    /// <summary>
    /// Mantiene baja la memoria que ve el usuario en el Administrador de tareas: una recolección completa y devolver al sistema
    /// las páginas que no se están usando (conjunto de trabajo). Se ejecuta al arrancar, al cerrar la ventana de ajustes
    /// y cada 10 minutos. Coste: unos milisegundos cada vez; las páginas que se necesiten vuelven solas.
    /// </summary>
    internal static class MemoryTrimmer
    {
        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimum, IntPtr maximum);

        private static DispatcherTimer? _periodic;
        private static DispatcherTimer? _soon;

        public static void Start()
        {
            if (_periodic != null) return;
            TrimSoon(TimeSpan.FromSeconds(25));   // deja que termine el arranque y la carga de iconos
            _periodic = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(10) };
            _periodic.Tick += (_, _) => Trim();
            _periodic.Start();
        }

        /// <summary>Recorta pasado un momento (varias peticiones seguidas se agrupan en una).</summary>
        public static void TrimSoon(TimeSpan? delay = null)
        {
            _soon?.Stop();
            _soon = new DispatcherTimer(DispatcherPriority.Background) { Interval = delay ?? TimeSpan.FromSeconds(8) };
            _soon.Tick += (s, _) =>
            {
                ((DispatcherTimer)s!).Stop();
                Trim();
            };
            _soon.Start();
        }

        public static void Trim()
        {
            try
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);

                using Process p = Process.GetCurrentProcess();
                SetProcessWorkingSetSize(p.Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch (Exception ex)
            {
                Logger.Debug("No se pudo recortar la memoria.", ex);
            }
        }
    }
}
