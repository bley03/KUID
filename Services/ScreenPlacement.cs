using System;
using System.Collections.Generic;
using System.Linq;
using KUID.Models;

namespace KUID.Services
{
    /// <summary>Rectángulo en PÍXELES FÍSICOS del escritorio virtual (puede tener coordenadas negativas).</summary>
    public readonly record struct PxRect(int Left, int Top, int Right, int Bottom)
    {
        public int Width  => Right - Left;
        public int Height => Bottom - Top;

        public static PxRect FromSize(int left, int top, int width, int height)
            => new PxRect(left, top, left + width, top + height);

        public long IntersectionArea(PxRect other)
        {
            long w = Math.Min(Right, other.Right)   - Math.Max(Left, other.Left);
            long h = Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top);
            return w > 0 && h > 0 ? w * h : 0;
        }
    }

    /// <summary>Un monitor tal como lo ve Windows en este instante (todo en píxeles físicos).</summary>
    public sealed record MonitorInfo(string DeviceName, PxRect Bounds, PxRect WorkArea, double DpiScale, bool IsPrimary);

    /// <summary>
    /// Geometría de ubicación de ventanas sobre monitores. LÓGICA PURA (sin WPF, sin Win32):
    /// se prueba de forma unitaria con monitores simulados.
    ///
    /// Idea central: la posición de un panel se recuerda como un ANCLA relativa a su monitor
    /// (qué monitor + fracción X/Y de su área), no como coordenadas absolutas. Así se puede
    /// reconstruir correctamente tras cambiar de resolución, de escala DPI o de monitor.
    /// </summary>
    public static class ScreenPlacement
    {
        /// <summary>Parte mínima del panel que debe seguir a la vista para poder agarrarlo.</summary>
        public const int MinVisibleWidth  = 120;
        public const int MinVisibleHeight = 40;

        private const double MaxRelative = 2.0;

        public static MonitorInfo? FindMonitor(string? deviceName, IReadOnlyList<MonitorInfo> monitors)
            => string.IsNullOrEmpty(deviceName)
                ? null
                : monitors.FirstOrDefault(m => string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));

        /// <summary>El monitor con mayor solape; si no hay ninguno, el más cercano al centro de la ventana.</summary>
        public static MonitorInfo? BestMonitor(PxRect rect, IReadOnlyList<MonitorInfo> monitors)
        {
            if (monitors.Count == 0) return null;

            MonitorInfo? best = null;
            long bestArea = 0;
            foreach (var m in monitors)
            {
                long area = rect.IntersectionArea(m.Bounds);
                if (area > bestArea) { bestArea = area; best = m; }
            }
            if (best != null) return best;

            double cx = (rect.Left + rect.Right) / 2.0;
            double cy = (rect.Top + rect.Bottom) / 2.0;
            return monitors.OrderBy(m => DistanceSquared(cx, cy, m.Bounds)).First();
        }

        private static double DistanceSquared(double x, double y, PxRect r)
        {
            double dx = Math.Max(Math.Max(r.Left - x, 0), x - r.Right);
            double dy = Math.Max(Math.Max(r.Top  - y, 0), y - r.Bottom);
            return dx * dx + dy * dy;
        }

        public static bool GeometryMatches(PlacementAnchor anchor, MonitorInfo monitor)
            => monitor.Bounds.Width == anchor.MonitorWidth && monitor.Bounds.Height == anchor.MonitorHeight;

        /// <summary>Crea el ancla de una ventana a partir de su rectángulo actual.</summary>
        public static PlacementAnchor? Capture(PxRect window, IReadOnlyList<MonitorInfo> monitors)
        {
            var m = BestMonitor(window, monitors);
            if (m == null || m.Bounds.Width <= 0 || m.Bounds.Height <= 0) return null;

            return new PlacementAnchor
            {
                MonitorDevice = m.DeviceName,
                MonitorWidth  = m.Bounds.Width,
                MonitorHeight = m.Bounds.Height,
                RelX = Math.Clamp((window.Left - m.Bounds.Left) / (double)m.Bounds.Width,  -MaxRelative, MaxRelative),
                RelY = Math.Clamp((window.Top  - m.Bounds.Top)  / (double)m.Bounds.Height, -MaxRelative, MaxRelative),
            };
        }

        /// <summary>
        /// Dónde debe quedar la ventana según su ancla con los monitores ACTUALES. Si su monitor ya
        /// no existe usa el principal, y si cambió de resolución reparte proporcionalmente. Mantiene
        /// el tamaño (jamás se redimensiona un panel por un cambio de pantalla) y garantiza que
        /// quede accesible.
        /// </summary>
        public static PxRect ResolveFromAnchor(PlacementAnchor anchor, int widthPx, int heightPx,
                                               IReadOnlyList<MonitorInfo> monitors)
        {
            var mon = FindMonitor(anchor.MonitorDevice, monitors)
                      ?? monitors.FirstOrDefault(m => m.IsPrimary)
                      ?? monitors.FirstOrDefault();
            if (mon == null) return PxRect.FromSize(0, 0, widthPx, heightPx);

            int left = mon.Bounds.Left + (int)Math.Round(anchor.RelX * mon.Bounds.Width,  MidpointRounding.AwayFromZero);
            int top  = mon.Bounds.Top  + (int)Math.Round(anchor.RelY * mon.Bounds.Height, MidpointRounding.AwayFromZero);

            return EnsureVisible(PxRect.FromSize(left, top, widthPx, heightPx), monitors);
        }

        /// <summary>
        /// Si la ventana ya es accesible (la barra de título está dentro del área de trabajo y se ve
        /// una porción útil en horizontal) la devuelve igual; si no, la desplaza lo mínimo necesario.
        /// NUNCA cambia el tamaño.
        /// </summary>
        public static PxRect EnsureVisible(PxRect rect, IReadOnlyList<MonitorInfo> monitors)
        {
            var mon = BestMonitor(rect, monitors);
            if (mon == null) return rect;

            var wa = mon.WorkArea;
            int minW = Math.Min(rect.Width,  MinVisibleWidth);
            int minH = Math.Min(rect.Height, MinVisibleHeight);

            int visibleW = Math.Min(rect.Right, wa.Right) - Math.Max(rect.Left, wa.Left);
            bool titleReachable = rect.Top >= wa.Top && rect.Top <= wa.Bottom - minH;

            if (visibleW >= minW && titleReachable) return rect;

            int left = Math.Max(wa.Left, Math.Min(rect.Left, wa.Right  - rect.Width));
            int top  = Math.Max(wa.Top,  Math.Min(rect.Top,  wa.Bottom - rect.Height));
            return PxRect.FromSize(left, top, rect.Width, rect.Height);
        }
    }

    /// <summary>
    /// Estado de ubicación de UN panel a lo largo de su vida. LÓGICA PURA.
    ///
    ///  • Home: sitio elegido por el usuario (ancla relativa a su monitor).
    ///  • Displaced: el panel está apartado TEMPORALMENTE (monitor desconectado, resolución distinta…)
    ///    y volverá a Home en cuanto la geometría original regrese. Lo que se guarda en disco
    ///    mientras está apartado es Home, no la posición temporal.
    /// </summary>
    public sealed class PlacementTracker
    {
        private PxRect _displacedAt;

        public PlacementAnchor? Home { get; private set; }
        public bool Displaced { get; private set; }

        public PlacementTracker(PlacementAnchor? home = null) { Home = home; }

        private static PxRect? Changed(PxRect current, PxRect target)
            => current == target ? (PxRect?)null : target;

        private static bool Near(PxRect a, PxRect b)
            => Math.Abs(a.Left - b.Left) <= 2 && Math.Abs(a.Top - b.Top) <= 2;

        /// <summary>
        /// Colocación inicial. <paramref name="current"/> es donde WPF dejó la ventana según las X/Y
        /// antiguas. Devuelve el rectángulo al que mover, o null si ya está bien.
        /// </summary>
        public PxRect? PlaceOnLoad(PxRect current, IReadOnlyList<MonitorInfo> monitors)
        {
            if (monitors.Count == 0) return null;

            // Datos antiguos sin ancla: solo garantizar accesibilidad.
            if (Home == null)
                return Changed(current, ScreenPlacement.EnsureVisible(current, monitors));

            var mon = ScreenPlacement.FindMonitor(Home.MonitorDevice, monitors);
            bool same = mon != null && ScreenPlacement.GeometryMatches(Home, mon);

            var target = ScreenPlacement.ResolveFromAnchor(Home, current.Width, current.Height, monitors);
            if (!same) { Displaced = true; _displacedAt = target; }
            return Changed(current, target);
        }

        /// <summary>
        /// Cambió el entorno (monitores, resolución, reanudación, Explorer…). Devuelve el rectángulo
        /// al que mover la ventana, o null si no hay que tocarla.
        /// </summary>
        public PxRect? Reconcile(PxRect current, IReadOnlyList<MonitorInfo> monitors)
        {
            if (monitors.Count == 0) return null;

            if (Home == null)
                return Changed(current, ScreenPlacement.EnsureVisible(current, monitors));

            var mon = ScreenPlacement.FindMonitor(Home.MonitorDevice, monitors);
            bool same = mon != null && ScreenPlacement.GeometryMatches(Home, mon);

            if (!Displaced)
            {
                if (same)
                {
                    // Misma geometría: la posición actual es la que el usuario eligió.
                    var visible = ScreenPlacement.EnsureVisible(current, monitors);
                    Home = ScreenPlacement.Capture(visible, monitors) ?? Home;
                    return Changed(current, visible);
                }

                // La geometría cambió: se aparta temporalmente; Home conserva el sitio original.
                var moved = ScreenPlacement.ResolveFromAnchor(Home, current.Width, current.Height, monitors);
                Displaced = true;
                _displacedAt = moved;
                return Changed(current, moved);
            }

            // Ya estaba apartado: o vuelve a casa (geometría original) o se recalcula para la nueva.
            var target = ScreenPlacement.ResolveFromAnchor(Home, current.Width, current.Height, monitors);
            if (same) Displaced = false;
            else _displacedAt = target;
            return Changed(current, target);
        }

        /// <summary>
        /// Ancla que debe guardarse en disco. <paramref name="settling"/> = true mientras Windows
        /// reorganiza las ventanas tras un cambio de entorno: en ese instante la posición actual
        /// no es fiable, así que se conserva el ancla anterior.
        /// </summary>
        public PlacementAnchor? AnchorForSave(PxRect current, IReadOnlyList<MonitorInfo> monitors, bool settling)
        {
            if (settling && Home != null) return Home;

            if (Displaced)
            {
                // Sigue donde la pusimos: no persistir la posición temporal.
                if (Near(current, _displacedAt)) return Home;

                // La movió el usuario estando apartada: esa es su nueva elección.
                Displaced = false;
            }

            var captured = ScreenPlacement.Capture(current, monitors);
            if (captured != null) Home = captured;
            return Home;
        }
    }
}
