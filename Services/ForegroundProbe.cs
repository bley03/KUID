using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KUID.Services
{
    /// <summary>Fuente de la ventana en primer plano (abstraída para poder probar el servicio sin Windows).</summary>
    public interface IForegroundProbe
    {
        /// <summary>Datos de la ventana en primer plano, o null si no hay ninguna o no se pudo leer. Nunca lanza.</summary>
        ForegroundSnapshot? Sample();
    }

    /// <summary>
    /// Lectura real vía user32. Solo consulta (GetForegroundWindow, GetWindowRect, GetMonitorInfo…): no engancha
    /// hooks ni inyecta nada en otros procesos, así que es seguro con juegos con anti-trampas.
    /// </summary>
    public sealed class Win32ForegroundProbe : IForegroundProbe
    {
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int  GWL_STYLE  = -16;
        private const long WS_CAPTION = 0x00C00000L;   // WS_BORDER | WS_DLGFRAME

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int  cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        private bool _failureLogged;

        public ForegroundSnapshot? Sample()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return null;

                if (!GetWindowRect(hwnd, out RECT w)) return null;

                IntPtr mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (mon == IntPtr.Zero || !GetMonitorInfo(mon, ref mi)) return null;

                bool covers = GameDetection.CoversMonitor(
                    w.Left, w.Top, w.Right, w.Bottom,
                    mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);

                long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
                bool hasCaption = (style & WS_CAPTION) == WS_CAPTION;

                GetWindowThreadProcessId(hwnd, out uint pid);
                bool own = pid == (uint)Environment.ProcessId;

                return new ForegroundSnapshot(ReadProcessName(pid), covers, hasCaption, own);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException
                                          or MarshalDirectiveException or DllNotFoundException or EntryPointNotFoundException)
            {
                // Registrar solo la primera vez: un fallo persistente no debe llenar el log cada pocos segundos.
                if (!_failureLogged)
                {
                    _failureLogged = true;
                    Logger.Warn("No se pudo leer la ventana en primer plano; la detección de juegos queda inactiva.", ex);
                }
                return null;
            }
        }

        private static string ReadProcessName(uint pid)
        {
            if (pid == 0) return string.Empty;
            try
            {
                using var p = Process.GetProcessById((int)pid);
                return ProcessNames.Normalize(p.ProcessName);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // El proceso terminó entre la lectura de la ventana y la del nombre, o no hay acceso: sin nombre
                // todavía se puede detectar pantalla completa; solo falla la coincidencia por lista.
                Logger.Debug($"No se pudo leer el nombre del proceso {pid}: {ex.Message}");
                return string.Empty;
            }
        }
    }
}
