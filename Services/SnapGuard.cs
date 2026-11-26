using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace KUID.Services
{
    /// <summary>
    /// Evita que Windows "ajuste" (Snap) los paneles de KUID.
    /// Al arrastrar una ventana redimensionable hacia un borde o esquina, Windows la maximiza o la parte a
    /// media pantalla (Aero Snap / Diseños de ajuste de Windows 11 / Win+Flechas). Un panel de KUID no es
    /// una ventana normal: maximizado tapa el escritorio y los demás paneles y deja la interfaz inutilizable.
    ///
    /// Windows solo ofrece el ajuste a ventanas con el estilo WS_MAXIMIZEBOX. Se le quita ese estilo (el panel
    /// sigue siendo redimensionable) y, por si algo lo maximiza igualmente, se bloquea SC_MAXIMIZE y se
    /// restaura cualquier estado maximizado.
    /// </summary>
    internal static class SnapGuard
    {
        private const int GWL_STYLE       = -16;
        private const int WS_MAXIMIZEBOX  = 0x00010000;
        private const int WM_SYSCOMMAND   = 0x0112;
        private const int SC_MAXIMIZE     = 0xF030;

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] private static extern int GetStyle(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")] private static extern int SetStyle(IntPtr hWnd, int nIndex, int dwNewLong);

        public static void Attach(Window window, IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return;

                int style = GetStyle(hwnd, GWL_STYLE);
                if ((style & WS_MAXIMIZEBOX) != 0)
                    SetStyle(hwnd, GWL_STYLE, style & ~WS_MAXIMIZEBOX);

                HwndSource.FromHwnd(hwnd)?.AddHook(Hook);

                // Red de seguridad: si algo lo maximiza igualmente (o un layout antiguo quedó así), se restaura.
                window.StateChanged += (_, _) =>
                {
                    if (window.WindowState == WindowState.Maximized)
                        window.WindowState = WindowState.Normal;
                };
            }
            catch (Exception err) { Logger.Warn("No se pudo desactivar el ajuste (Snap) de Windows en un panel", err); }
        }

        private static IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Los 4 bits bajos de wParam los usa el sistema: se enmascaran.
            if (msg == WM_SYSCOMMAND && (wParam.ToInt64() & 0xFFF0) == SC_MAXIMIZE)
                handled = true;
            return IntPtr.Zero;
        }
    }
}
