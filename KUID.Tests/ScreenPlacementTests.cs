using System.Collections.Generic;
using KUID.Models;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    /// <summary>Monitores simulados compartidos por las pruebas de ubicación.</summary>
    internal static class Monitors
    {
        public static MonitorInfo Mon(string device, int left, int top, int width, int height,
                                      bool primary = false, double dpi = 1.0, int taskbar = 40)
            => new MonitorInfo(device,
                               new PxRect(left, top, left + width, top + height),
                               new PxRect(left, top, left + width, top + height - taskbar),
                               dpi, primary);

        public static readonly MonitorInfo Primary1080 = Mon("DISPLAY1", 0, 0, 1920, 1080, primary: true);
        public static readonly MonitorInfo Primary720  = Mon("DISPLAY1", 0, 0, 1280, 720,  primary: true);
        /// <summary>Monitor a la IZQUIERDA del principal: todas sus coordenadas son negativas.</summary>
        public static readonly MonitorInfo Left1080    = Mon("DISPLAY2", -1920, 0, 1920, 1080);
        /// <summary>Monitor a la derecha del principal.</summary>
        public static readonly MonitorInfo Right1440   = Mon("DISPLAY3", 1920, 0, 2560, 1440, dpi: 1.5);

        public static IReadOnlyList<MonitorInfo> Only(params MonitorInfo[] m) => m;
    }

    public class ScreenPlacementTests
    {
        [Fact]
        public void BestMonitor_picks_the_monitor_with_the_largest_overlap()
        {
            var mons = Monitors.Only(Monitors.Primary1080, Monitors.Right1440);
            // 100 px en el principal, 300 px en el derecho
            var rect = PxRect.FromSize(1820, 200, 400, 300);

            Assert.Equal("DISPLAY3", ScreenPlacement.BestMonitor(rect, mons)!.DeviceName);
        }

        [Fact]
        public void BestMonitor_without_overlap_picks_the_nearest()
        {
            var mons = Monitors.Only(Monitors.Primary1080, Monitors.Right1440);
            var rect = PxRect.FromSize(9000, 100, 300, 300);

            Assert.Equal("DISPLAY3", ScreenPlacement.BestMonitor(rect, mons)!.DeviceName);
        }

        [Fact]
        public void BestMonitor_with_no_monitors_returns_null()
        {
            Assert.Null(ScreenPlacement.BestMonitor(PxRect.FromSize(0, 0, 10, 10), Monitors.Only()));
        }

        [Fact]
        public void Capture_stores_the_monitor_and_relative_fractions()
        {
            var a = ScreenPlacement.Capture(PxRect.FromSize(960, 540, 300, 200), Monitors.Only(Monitors.Primary1080))!;

            Assert.Equal("DISPLAY1", a.MonitorDevice);
            Assert.Equal(1920, a.MonitorWidth);
            Assert.Equal(1080, a.MonitorHeight);
            Assert.Equal(0.5, a.RelX);
            Assert.Equal(0.5, a.RelY);
        }

        [Fact]
        public void Capture_on_a_monitor_to_the_left_uses_that_monitors_origin()
        {
            var a = ScreenPlacement.Capture(PxRect.FromSize(-960, 0, 300, 200),
                                            Monitors.Only(Monitors.Primary1080, Monitors.Left1080))!;

            Assert.Equal("DISPLAY2", a.MonitorDevice);
            Assert.Equal(0.5, a.RelX);
            Assert.Equal(0.0, a.RelY);
        }

        [Fact]
        public void Capture_then_Resolve_on_unchanged_monitors_returns_the_exact_original_rect()
        {
            var mons = Monitors.Only(Monitors.Primary1080, Monitors.Left1080, Monitors.Right1440);
            var rects = new[]
            {
                PxRect.FromSize(1200, 300, 400, 500),
                PxRect.FromSize(7, 13, 281, 321),
                PxRect.FromSize(-1500, 100, 400, 400),     // monitor izquierdo
                PxRect.FromSize(3000, 777, 333, 444),      // monitor derecho
            };

            foreach (var r in rects)
            {
                var anchor = ScreenPlacement.Capture(r, mons)!;
                Assert.Equal(r, ScreenPlacement.ResolveFromAnchor(anchor, r.Width, r.Height, mons));
            }
        }

        [Fact]
        public void Resolve_when_the_monitor_is_gone_falls_back_to_the_primary_proportionally()
        {
            var anchor = new PlacementAnchor { MonitorDevice = "DISPLAY2", MonitorWidth = 1920, MonitorHeight = 1080, RelX = 0.25, RelY = 0.1 };

            var r = ScreenPlacement.ResolveFromAnchor(anchor, 400, 300, Monitors.Only(Monitors.Primary1080));

            Assert.Equal(PxRect.FromSize(480, 108, 400, 300), r);
        }

        [Fact]
        public void Resolve_after_a_resolution_change_distributes_proportionally()
        {
            var anchor = new PlacementAnchor { MonitorDevice = "DISPLAY1", MonitorWidth = 1920, MonitorHeight = 1080, RelX = 0.5, RelY = 0.5 };

            var r = ScreenPlacement.ResolveFromAnchor(anchor, 300, 200, Monitors.Only(Monitors.Primary720));

            Assert.Equal(PxRect.FromSize(640, 360, 300, 200), r);
        }

        [Fact]
        public void EnsureVisible_leaves_an_accessible_window_untouched()
        {
            var r = PxRect.FromSize(100, 100, 400, 500);
            Assert.Equal(r, ScreenPlacement.EnsureVisible(r, Monitors.Only(Monitors.Primary1080)));
        }

        [Fact]
        public void EnsureVisible_accepts_negative_coordinates_on_a_monitor_to_the_left()
        {
            var r = PxRect.FromSize(-1500, 100, 400, 400);
            Assert.Equal(r, ScreenPlacement.EnsureVisible(r, Monitors.Only(Monitors.Primary1080, Monitors.Left1080)));
        }

        [Fact]
        public void EnsureVisible_moves_a_window_that_is_far_off_screen_just_enough()
        {
            var r = ScreenPlacement.EnsureVisible(PxRect.FromSize(5000, 300, 400, 500), Monitors.Only(Monitors.Primary1080));
            Assert.Equal(PxRect.FromSize(1520, 300, 400, 500), r);   // pegada al borde derecho del área de trabajo
        }

        [Fact]
        public void EnsureVisible_pulls_back_a_window_whose_title_bar_is_above_the_screen()
        {
            var r = ScreenPlacement.EnsureVisible(PxRect.FromSize(100, -300, 400, 500), Monitors.Only(Monitors.Primary1080));
            Assert.Equal(PxRect.FromSize(100, 0, 400, 500), r);
        }

        [Fact]
        public void EnsureVisible_respects_the_taskbar_work_area()
        {
            // Título por debajo del área de trabajo (tapado por la barra de tareas de 40 px).
            var r = ScreenPlacement.EnsureVisible(PxRect.FromSize(100, 1060, 400, 300), Monitors.Only(Monitors.Primary1080));
            Assert.Equal(PxRect.FromSize(100, 740, 400, 300), r);   // bottom = 1040 (borde del área de trabajo)
        }

        [Fact]
        public void EnsureVisible_never_resizes_even_when_the_window_is_larger_than_the_work_area()
        {
            var r = PxRect.FromSize(0, 0, 2400, 1500);
            var fixedRect = ScreenPlacement.EnsureVisible(r, Monitors.Only(Monitors.Primary1080));

            Assert.Equal(2400, fixedRect.Width);
            Assert.Equal(1500, fixedRect.Height);
        }

        [Fact]
        public void EnsureVisible_keeps_size_when_it_has_to_move_an_oversized_window()
        {
            var fixedRect = ScreenPlacement.EnsureVisible(PxRect.FromSize(-5000, 3000, 2400, 1500), Monitors.Only(Monitors.Primary1080));

            Assert.Equal(2400, fixedRect.Width);
            Assert.Equal(1500, fixedRect.Height);
            Assert.Equal(0, fixedRect.Left);   // lo más a la izquierda posible
        }
    }
}
