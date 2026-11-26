using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KUID.Services
{
    /// <summary>
    /// Memoria del proceso tal y como la muestra el Administrador de tareas en la columna «Memoria»:
    /// el conjunto de trabajo PRIVADO (RAM física que solo usa este proceso).
    /// <c>PrivateMemorySize64</c> NO sirve para esto: es la memoria «comprometida» (reservada), que casi
    /// siempre es mucho mayor que la RAM realmente ocupada.
    /// </summary>
    internal static class ProcessMemory
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_MEMORY_COUNTERS_EX2
        {
            public uint cb;
            public uint PageFaultCount;
            public UIntPtr PeakWorkingSetSize;
            public UIntPtr WorkingSetSize;
            public UIntPtr QuotaPeakPagedPoolUsage;
            public UIntPtr QuotaPagedPoolUsage;
            public UIntPtr QuotaPeakNonPagedPoolUsage;
            public UIntPtr QuotaNonPagedPoolUsage;
            public UIntPtr PagefileUsage;
            public UIntPtr PeakPagefileUsage;
            public UIntPtr PrivateUsage;
            public UIntPtr PrivateWorkingSetSize;
            public ulong SharedCommitUsage;
        }

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool GetProcessMemoryInfo(IntPtr process, out PROCESS_MEMORY_COUNTERS_EX2 counters, uint size);

        /// <summary>Bytes de RAM privada en uso (igual que el Administrador de tareas). Si el sistema no lo ofrece, el conjunto de trabajo total.</summary>
        public static long PrivateWorkingSetBytes()
        {
            using Process p = Process.GetCurrentProcess();
            try
            {
                if (GetProcessMemoryInfo(p.Handle, out var c, (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS_EX2>())
                    && (long)c.PrivateWorkingSetSize > 0)
                    return (long)c.PrivateWorkingSetSize;
            }
            catch (Exception ex)
            {
                Logger.Debug("No se pudo leer el conjunto de trabajo privado.", ex);
            }

            p.Refresh();
            return p.WorkingSet64;
        }

        public static double PrivateWorkingSetMb() => PrivateWorkingSetBytes() / (1024.0 * 1024.0);
    }
}
