using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace KUID.Services
{
    /// <summary>
    /// Enumera los monitores conectados con su geometría REAL en píxeles físicos y su escala DPI.
    /// Win32 puro (EnumDisplayMonitors + GetMonitorInfo + GetDpiForMonitor): no depende de las
    /// conversiones de unidades de WPF, que son la fuente habitual de errores con varios monitores.
    /// La aplicación es PerMonitorV2 (ver app.manifest), así que estas coordenadas son físicas.
    /// </summary>
    public static class MonitorService
    {
        public static IReadOnlyList<MonitorInfo> GetMonitors()
        {
            var result = new List<MonitorInfo>();

            try
            {
                MonitorEnumProc callback = (IntPtr hMonitor, IntPtr hdc, ref NativeRect rect, IntPtr data) =>
                {
                    var info = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>() };
                    if (GetMonitorInfo(hMonitor, ref info))
                    {
                        result.Add(new MonitorInfo(
                            info.szDevice ?? string.Empty,
                            ToPx(info.rcMonitor),
                            ToPx(info.rcWork),
                            GetScale(hMonitor),
                            (info.dwFlags & MONITORINFOF_PRIMARY) != 0));
                    }
                    return true;
                };

                if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero))
                    Logger.Warn("EnumDisplayMonitors devolvió false.");

                GC.KeepAlive(callback);
            }
            catch (Exception ex)
            {
                Logger.Error("No se pudieron enumerar los monitores.", ex);
            }

            return result;
        }

        private static PxRect ToPx(NativeRect r) => new PxRect(r.Left, r.Top, r.Right, r.Bottom);

        private static double GetScale(IntPtr hMonitor)
        {
            try
            {
                // MDT_EFFECTIVE_DPI = 0
                if (GetDpiForMonitor(hMonitor, 0, out uint dpiX, out _) == 0 && dpiX > 0)
                    return dpiX / 96.0;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                Logger.Debug("GetDpiForMonitor no disponible en este Windows; se asume 100%.", ex);
            }
            return 1.0;
        }

        // ── Win32 ─────────────────────────────────────────────────────────────
        private const int MONITORINFOF_PRIMARY = 1;

        private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref NativeRect lprcMonitor, IntPtr dwData);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfoEx
        {
            public int cbSize;
            public NativeRect rcMonitor;
            public NativeRect rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx lpmi);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out uint dpiX, out uint dpiY);
    }
}
