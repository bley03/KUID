using Microsoft.Win32;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace KUID.Services
{
    /// <summary>
    /// Centralises all Windows OS integration:
    ///   - DWM Acrylic (Win11) / BlurBehind (Win10) per-panel
    ///   - Reactive dark/light mode detection
    ///   - Monitor change recovery (keeps panels on screen)
    ///   - DPI-change notification
    /// </summary>
    public sealed class WindowsIntegrationService : IDisposable
    {
        // ── Singleton ──────────────────────────────────────────────────────────
        private static WindowsIntegrationService? _instance;
        public static WindowsIntegrationService Instance =>
            _instance ??= new WindowsIntegrationService();
        private WindowsIntegrationService() { }

        // ── State ──────────────────────────────────────────────────────────────
        private bool _disposed;

        // Cached OS version checks (computed once)
        public static readonly bool IsWindows11 = IsWin11();
        public static readonly bool IsWindows10 = Environment.OSVersion.Version.Major >= 10;

        // ── Dark mode ──────────────────────────────────────────────────────────
        public bool IsDarkMode { get; private set; } = ReadDarkMode();

        public event Action<bool>? ThemeChanged;  // true = dark

        // ── Startup ───────────────────────────────────────────────────────────
        public void Start()
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            // Los cambios de pantalla los gestiona DesktopEnvironmentWatcher (con debounce y sin
            // pisar las posiciones guardadas): ya no se escucha DisplaySettingsChanged aquí.
        }

        public void Stop()
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        }

        // ── DWM Glass effect ──────────────────────────────────────────────────
        /// <summary>
        /// Extends DWM frame into the entire client area (margins = -1).
        /// This tells DWM to hand the entire window surface to WPF, which
        /// is the only reliable way to keep a WPF semi-transparent background
        /// stable on both Win10 and Win11 without Acrylic interfering.
        /// </summary>
        public static void ApplyGlassEffect(IntPtr hwnd)
        {
            try
            {
                // Extend frame into the entire client area — WPF owns all rendering
                var margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1,
                                            cyTopHeight = -1, cyBottomHeight = -1 };
                DwmExtendFrameIntoClientArea(hwnd, ref margins);

                // Disable DWM transitions that can cause a white flash during repaint
                int transitions = 0;
                DwmSetWindowAttribute(hwnd, 3, ref transitions, sizeof(int));
            }
            catch (System.Exception err) { Logger.Debug("Efecto DWM no disponible", err); }
        }

        /// <summary>
        /// Re-applies glass when DWM composition changes (e.g. theme switch, sleep/wake).
        /// Call this from WndProc when WM_DWMCOMPOSITIONCHANGED (0x031E) fires.
        /// </summary>
        public static void ReapplyGlassEffect(IntPtr hwnd)
        {
            try
            {
                var margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1,
                                            cyTopHeight = -1, cyBottomHeight = -1 };
                DwmExtendFrameIntoClientArea(hwnd, ref margins);
            }
            catch (System.Exception err) { Logger.Debug("Efecto DWM no disponible", err); }
        }

        // ── Dark mode ─────────────────────────────────────────────────────────
        private static bool ReadDarkMode()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                var val = key?.GetValue("AppsUseLightTheme");
                return val is int i && i == 0;
            }
            catch (System.Exception err) { Logger.Warn("No se pudo leer el tema de Windows", err); return false; }
        }

        /// <summary>
        /// Tells Windows that this window prefers dark title bar chrome.
        /// </summary>
        public static void ApplyDarkTitleBar(IntPtr hwnd, bool dark)
        {
            try
            {
                int use = dark ? 1 : 0;
                // DWMWA_USE_IMMERSIVE_DARK_MODE = 20
                DwmSetWindowAttribute(hwnd, 20, ref use, sizeof(int));
            }
            catch (System.Exception err) { Logger.Debug("Modo oscuro de la barra de título no disponible", err); }
        }

        // ── Monitor change recovery ────────────────────────────────────────────
        /// <summary>
        /// Ensures the given window is reachable on a connected screen (physical pixels, per-monitor,
        /// never resizes it). Full re-placement logic lives in PlacementService / ScreenPlacement.
        /// </summary>
        public static void EnsureOnScreen(Window window)
            => PlacementService.Instance.EnsureWindowVisible(window);

        // ── DPI helpers ───────────────────────────────────────────────────────
        /// <summary>Returns the DPI scale factor for a given window (1.0 = 96dpi).</summary>
        public static double GetDpiScale(Window window)
        {
            try
            {
                var source = PresentationSource.FromVisual(window);
                return source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            }
            catch (System.Exception err) { Logger.Debug("No se pudo leer el DPI; se asume 100%", err); return 1.0; }
        }

        // ── Event handlers ────────────────────────────────────────────────────
        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            // El usuario cambió su color de acento en Configuración de Windows:
            // reaplicamos el acento a toda la app en tiempo real.
            if (e.Category == UserPreferenceCategory.Color)
            {
                Application.Current?.Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => AccentColorService.ApplySystemAccent()));
            }

            if (e.Category != UserPreferenceCategory.General) return;

            bool dark = ReadDarkMode();
            if (dark == IsDarkMode) return;

            IsDarkMode = dark;
            Application.Current?.Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() => ThemeChanged?.Invoke(dark)));
        }


        // ── OS version detection ──────────────────────────────────────────────
        private static bool IsWin11()
        {
            // Win11 = build 22000+
            try
            {
                var ver = Environment.OSVersion.Version;
                if (ver.Major < 10) return false;
                // Read build from registry — OSVersion.Build is capped at 9999 in older runtimes
                using var key = Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                var build = key?.GetValue("CurrentBuildNumber");
                if (build is string s && int.TryParse(s, out int b))
                    return b >= 22000;
                return ver.Build >= 22000;
            }
            catch (System.Exception err) { Logger.Warn("No se pudo leer la versión de Windows", err); return false; }
        }

        // ── Dispose ───────────────────────────────────────────────────────────
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }

        // ── Native API ────────────────────────────────────────────────────────
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(
            IntPtr hwnd, ref MARGINS pMarInset);

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DWM_BLURBEHIND
        {
            public uint   dwFlags;
            public bool   fEnable;
            public IntPtr hRgnBlur;
            public bool   fTransitionOnMaximized;
        }
    }
}
