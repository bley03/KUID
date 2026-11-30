using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace KUID.Services
{
    /// <summary>
    /// Cierra un ContextMenu cuando el usuario hace clic FUERA de él (en el escritorio, en otra ventana…).
    ///
    /// Por qué hace falta: los paneles son ventanas WS_EX_NOACTIVATE de escritorio. WPF cierra un menú al perder el
    /// foco o la captura del ratón, y estas ventanas nunca los tienen, así que el menú solo se cerraba al pulsar
    /// dentro del panel. Aquí se vigila el estado físico del ratón mientras el menú está abierto.
    /// </summary>
    internal static class OutsideClickCloser
    {
        private const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02, VK_MBUTTON = 0x04;

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);

        private static bool AnyButtonDown() =>
            ((GetAsyncKeyState(VK_LBUTTON) | GetAsyncKeyState(VK_RBUTTON) | GetAsyncKeyState(VK_MBUTTON)) & 0x8000) != 0;

        /// <summary>Empieza a vigilar el menú; se detiene solo cuando el menú se cierra.</summary>
        public static void Watch(ContextMenu menu)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
            bool armed = false;   // se arma al soltar todos los botones: el clic que abrió el menú no cuenta

            System.Windows.RoutedEventHandler closed = null!;
            closed = (_, _) =>
            {
                timer.Stop();
                menu.Closed -= closed;
            };
            menu.Closed += closed;

            timer.Tick += (_, _) =>
            {
                if (!menu.IsOpen) { timer.Stop(); menu.Closed -= closed; return; }

                bool down = AnyButtonDown();
                if (!down) { armed = true; return; }
                if (!armed) return;

                if (!GetCursorPos(out POINT cur)) return;
                var src = PresentationSource.FromVisual(menu) as HwndSource;
                if (src == null) return;
                if (!GetWindowRect(src.Handle, out RECT rc)) return;

                bool inside = cur.X >= rc.Left && cur.X < rc.Right && cur.Y >= rc.Top && cur.Y < rc.Bottom;
                if (!inside) menu.IsOpen = false;
            };
            timer.Start();
        }
    }
}
