using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using KUID.Models;

namespace KUID.Services
{
    /// <summary>
    /// Capa fina entre las ventanas WPF y la lógica pura de <see cref="ScreenPlacement"/> /
    /// <see cref="PlacementTracker"/>. Mantiene un tracker por ventana (sin retenerla en memoria:
    /// <see cref="ConditionalWeakTable{TKey,TValue}"/>) y mueve las ventanas en PÍXELES FÍSICOS con
    /// SetWindowPos, evitando los redondeos de Window.Left/Top en pantallas con DPI distinto.
    /// Todos los métodos se llaman desde el hilo de interfaz.
    /// </summary>
    public sealed class PlacementService
    {
        private static readonly Lazy<PlacementService> _instance = new(() => new PlacementService());
        public static PlacementService Instance => _instance.Value;
        private PlacementService() { }

        private readonly ConditionalWeakTable<Window, PlacementTracker> _trackers = new();
        private DateTime _settlingUntilUtc = DateTime.MinValue;

        /// <summary>Durante este intervalo Windows aún reorganiza ventanas: no se debe fiar de sus posiciones.</summary>
        public bool IsSettling => DateTime.UtcNow < _settlingUntilUtc;

        public void MarkSettling(TimeSpan duration)
        {
            var until = DateTime.UtcNow + duration;
            if (until > _settlingUntilUtc) _settlingUntilUtc = until;
        }

        private PlacementTracker TrackerFor(Window w) => _trackers.GetValue(w, _ => new PlacementTracker());

        // ── Carga ─────────────────────────────────────────────────────────────
        /// <summary>
        /// Coloca la ventana (ya mostrada) según su ancla guardada. Sin ancla (datos antiguos)
        /// solo se garantiza que sea accesible. Un fallo aquí jamás debe impedir el arranque.
        /// </summary>
        public void RestoreOnLoad(Window window, PlacementAnchor? anchor)
        {
            try
            {
                var tracker = new PlacementTracker(anchor);
                _trackers.Remove(window);
                _trackers.Add(window, tracker);

                if (!TryGetRect(window, out var hwnd, out var current)) return;

                var target = tracker.PlaceOnLoad(current, MonitorService.GetMonitors());
                if (target.HasValue) MoveTo(hwnd, target.Value);
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo restaurar la posición de una ventana.", ex);
            }
        }

        // ── Guardado ──────────────────────────────────────────────────────────
        /// <summary>Ancla que debe persistirse para esta ventana (null si no se puede determinar).</summary>
        public PlacementAnchor? AnchorForSave(Window window)
        {
            try
            {
                var tracker = TrackerFor(window);
                if (!TryGetRect(window, out _, out var current))
                    return tracker.Home;

                return tracker.AnchorForSave(current, MonitorService.GetMonitors(), IsSettling);
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo calcular la ubicación relativa de una ventana.", ex);
                return null;
            }
        }

        // ── Cambio de entorno ─────────────────────────────────────────────────
        /// <summary>
        /// Reajusta todas las ventanas tras un cambio de monitores/resolución/DPI. Devuelve cuántas
        /// se movieron. No guarda nada en disco: la posición original (Home) se conserva en memoria.
        /// </summary>
        public int ReconcileAll(IEnumerable<Window> windows)
        {
            int moved = 0;
            var monitors = MonitorService.GetMonitors();

            if (monitors.Count == 0)
            {
                Logger.Warn("Sin monitores detectados; no se reubica ninguna ventana.");
                return 0;
            }

            foreach (var w in windows)
            {
                try
                {
                    if (!TryGetRect(w, out var hwnd, out var current)) continue;

                    var target = TrackerFor(w).Reconcile(current, monitors);
                    if (target.HasValue)
                    {
                        MoveTo(hwnd, target.Value);
                        moved++;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warn("No se pudo reubicar una ventana tras el cambio de pantalla.", ex);
                }
            }

            return moved;
        }

        /// <summary>Garantiza que una ventana concreta sea accesible (sustituye al antiguo EnsureOnScreen).</summary>
        public void EnsureWindowVisible(Window window)
        {
            try
            {
                if (!TryGetRect(window, out var hwnd, out var current)) return;
                var fixedRect = ScreenPlacement.EnsureVisible(current, MonitorService.GetMonitors());
                if (fixedRect != current) MoveTo(hwnd, fixedRect);
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo asegurar que la ventana sea visible.", ex);
            }
        }

        // ── Área de trabajo del monitor de una ventana (en unidades WPF) ──────
        /// <summary>
        /// Área de trabajo del monitor en el que está la ventana, en unidades lógicas de ESA ventana.
        /// Para el monitor principal coincide con SystemParameters.WorkArea.
        /// </summary>
        public Rect GetWorkAreaDip(Window window)
        {
            try
            {
                if (TryGetRect(window, out _, out var current))
                {
                    var mon = ScreenPlacement.BestMonitor(current, MonitorService.GetMonitors());
                    if (mon != null)
                    {
                        double scale = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11
                                       ?? mon.DpiScale;
                        if (scale <= 0) scale = 1.0;

                        var wa = mon.WorkArea;
                        return new Rect(wa.Left / scale, wa.Top / scale, wa.Width / scale, wa.Height / scale);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Debug("No se pudo obtener el área de trabajo del monitor; se usa la del principal.", ex);
            }

            return SystemParameters.WorkArea;
        }

        // ── Win32 ─────────────────────────────────────────────────────────────
        private static bool TryGetRect(Window w, out IntPtr hwnd, out PxRect rect)
        {
            rect = default;
            hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return false;
            if (!GetWindowRect(hwnd, out var r)) return false;
            rect = new PxRect(r.Left, r.Top, r.Right, r.Bottom);
            return true;
        }

        private static void MoveTo(IntPtr hwnd, PxRect r)
        {
            const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;
            if (!SetWindowPos(hwnd, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, SWP_NOZORDER | SWP_NOACTIVATE))
                Logger.Warn($"SetWindowPos falló al mover una ventana a ({r.Left},{r.Top}).");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int x, int y, int cx, int cy, uint uFlags);
    }
}
