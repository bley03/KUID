using KUID.Models;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class PlacementTrackerTests
    {
        private static PlacementAnchor AnchorOf(PxRect r, params MonitorInfo[] mons)
            => ScreenPlacement.Capture(r, mons)!;

        // ── Carga ───────────────────────────────────────────────────────────
        [Fact]
        public void Legacy_data_without_anchor_is_only_made_accessible()
        {
            var t = new PlacementTracker();
            var mons = Monitors.Only(Monitors.Primary1080);

            Assert.Null(t.PlaceOnLoad(PxRect.FromSize(100, 100, 300, 300), mons));
            Assert.NotNull(t.PlaceOnLoad(PxRect.FromSize(5000, 100, 300, 300), mons));
        }

        [Fact]
        public void Load_with_anchor_places_the_window_exactly_where_it_was_saved()
        {
            var saved = PxRect.FromSize(1200, 300, 400, 500);
            var t = new PlacementTracker(AnchorOf(saved, Monitors.Primary1080));

            // WPF la dejó en otro sitio (redondeos de DPI, X/Y antiguas...)
            var target = t.PlaceOnLoad(PxRect.FromSize(100, 100, 400, 500), Monitors.Only(Monitors.Primary1080));

            Assert.Equal(saved, target);
            Assert.False(t.Displaced);
        }

        [Fact]
        public void Load_with_anchor_already_in_place_requires_no_move()
        {
            var saved = PxRect.FromSize(1200, 300, 400, 500);
            var t = new PlacementTracker(AnchorOf(saved, Monitors.Primary1080));

            Assert.Null(t.PlaceOnLoad(saved, Monitors.Only(Monitors.Primary1080)));
        }

        [Fact]
        public void Load_when_the_monitor_is_missing_displaces_the_panel_but_remembers_home()
        {
            var onLeft = PxRect.FromSize(-1500, 100, 400, 400);
            var both = Monitors.Only(Monitors.Primary1080, Monitors.Left1080);
            var t = new PlacementTracker(AnchorOf(onLeft, both.ToArrayOf()));

            var moved = t.PlaceOnLoad(onLeft, Monitors.Only(Monitors.Primary1080));

            Assert.Equal(PxRect.FromSize(420, 100, 400, 400), moved);
            Assert.True(t.Displaced);
            Assert.Equal("DISPLAY2", t.Home!.MonitorDevice);
        }

        // ── Desconexión y reconexión ────────────────────────────────────────
        [Fact]
        public void Unplug_then_replug_a_monitor_restores_the_exact_original_position()
        {
            var original = PxRect.FromSize(-1500, 100, 400, 400);
            var both = new[] { Monitors.Primary1080, Monitors.Left1080 };
            var t = new PlacementTracker(AnchorOf(original, both));

            // 1. se desconecta el monitor izquierdo
            var displaced = t.Reconcile(original, Monitors.Only(Monitors.Primary1080));
            Assert.Equal(PxRect.FromSize(420, 100, 400, 400), displaced);
            Assert.True(t.Displaced);

            // 2. se vuelve a conectar
            var restored = t.Reconcile(displaced!.Value, Monitors.Only(Monitors.Primary1080, Monitors.Left1080));
            Assert.Equal(original, restored);
            Assert.False(t.Displaced);
        }

        [Fact]
        public void Saving_while_displaced_persists_the_original_home_not_the_temporary_spot()
        {
            var original = PxRect.FromSize(-1500, 100, 400, 400);
            var t = new PlacementTracker(AnchorOf(original, Monitors.Primary1080, Monitors.Left1080));
            var displaced = t.Reconcile(original, Monitors.Only(Monitors.Primary1080))!.Value;

            var anchor = t.AnchorForSave(displaced, Monitors.Only(Monitors.Primary1080), settling: false)!;

            Assert.Equal("DISPLAY2", anchor.MonitorDevice);
            Assert.Equal(1920, anchor.MonitorWidth);
            Assert.Equal(0.21875, anchor.RelX);
            Assert.True(t.Displaced);   // sigue apartado
        }

        // ── Cambio de resolución (p. ej. un juego) ──────────────────────────
        [Fact]
        public void A_resolution_change_and_back_returns_to_the_exact_original_position()
        {
            var original = PxRect.FromSize(960, 540, 300, 200);
            var t = new PlacementTracker(AnchorOf(original, Monitors.Primary1080));

            var low = t.Reconcile(original, Monitors.Only(Monitors.Primary720));
            Assert.Equal(PxRect.FromSize(640, 360, 300, 200), low);
            Assert.True(t.Displaced);

            var back = t.Reconcile(low!.Value, Monitors.Only(Monitors.Primary1080));
            Assert.Equal(original, back);
            Assert.False(t.Displaced);
        }

        [Fact]
        public void Several_resolution_changes_in_a_row_never_lose_the_original_position()
        {
            var original = PxRect.FromSize(1500, 700, 300, 200);
            var t = new PlacementTracker(AnchorOf(original, Monitors.Primary1080));

            var cur = original;
            foreach (var m in new[] { Monitors.Primary720, Monitors.Primary1080, Monitors.Primary720, Monitors.Primary720, Monitors.Primary1080 })
                cur = t.Reconcile(cur, Monitors.Only(m)) ?? cur;

            Assert.Equal(original, cur);
        }

        // ── Seguimiento del usuario ─────────────────────────────────────────
        [Fact]
        public void When_nothing_changed_the_tracker_follows_the_users_moves()
        {
            var t = new PlacementTracker(AnchorOf(PxRect.FromSize(960, 540, 300, 200), Monitors.Primary1080));
            var mons = Monitors.Only(Monitors.Primary1080);
            var moved = PxRect.FromSize(300, 300, 300, 200);   // el usuario lo arrastró

            Assert.Null(t.Reconcile(moved, mons));   // no se le devuelve al sitio anterior

            var anchor = t.AnchorForSave(moved, mons, settling: false)!;
            Assert.Equal(300 / 1920.0, anchor.RelX);
        }

        [Fact]
        public void If_the_user_moves_a_displaced_panel_that_new_spot_becomes_its_home()
        {
            var original = PxRect.FromSize(960, 540, 300, 200);
            var t = new PlacementTracker(AnchorOf(original, Monitors.Primary1080));
            t.Reconcile(original, Monitors.Only(Monitors.Primary720));   // apartado a 720p

            var userSpot = PxRect.FromSize(100, 100, 300, 200);
            var anchor = t.AnchorForSave(userSpot, Monitors.Only(Monitors.Primary720), settling: false)!;

            Assert.False(t.Displaced);
            Assert.Equal(1280, anchor.MonitorWidth);
            Assert.Equal(100 / 1280.0, anchor.RelX);
        }

        [Fact]
        public void While_windows_is_settling_the_previous_home_is_kept()
        {
            var original = PxRect.FromSize(960, 540, 300, 200);
            var t = new PlacementTracker(AnchorOf(original, Monitors.Primary1080));

            // Windows acaba de mover la ventana por su cuenta: esa posición no es fiable.
            var anchor = t.AnchorForSave(PxRect.FromSize(0, 0, 300, 200), Monitors.Only(Monitors.Primary720), settling: true)!;

            Assert.Equal(0.5, anchor.RelX);
            Assert.Equal(1920, anchor.MonitorWidth);
        }

        [Fact]
        public void A_new_panel_gets_an_anchor_the_first_time_it_is_saved()
        {
            var t = new PlacementTracker();
            var anchor = t.AnchorForSave(PxRect.FromSize(480, 270, 300, 200), Monitors.Only(Monitors.Primary1080), settling: false)!;

            Assert.Equal("DISPLAY1", anchor.MonitorDevice);
            Assert.Equal(0.25, anchor.RelX);
            Assert.Equal(0.25, anchor.RelY);
        }

        // ── Otros ───────────────────────────────────────────────────────────
        [Fact]
        public void Attaching_an_extra_monitor_does_not_move_panels_on_the_primary()
        {
            var r = PxRect.FromSize(1200, 300, 400, 500);
            var t = new PlacementTracker(AnchorOf(r, Monitors.Primary1080));

            Assert.Null(t.Reconcile(r, Monitors.Only(Monitors.Primary1080, Monitors.Left1080, Monitors.Right1440)));
            Assert.False(t.Displaced);
        }

        [Fact]
        public void With_no_monitors_detected_nothing_is_moved()
        {
            var t = new PlacementTracker(AnchorOf(PxRect.FromSize(10, 10, 300, 200), Monitors.Primary1080));

            Assert.Null(t.Reconcile(PxRect.FromSize(10, 10, 300, 200), Monitors.Only()));
            Assert.Null(t.PlaceOnLoad(PxRect.FromSize(10, 10, 300, 200), Monitors.Only()));
        }

        [Fact]
        public void The_size_of_the_panel_is_never_changed_by_a_displacement()
        {
            var original = PxRect.FromSize(100, 100, 1500, 900);
            var t = new PlacementTracker(AnchorOf(original, Monitors.Primary1080));

            var moved = t.Reconcile(original, Monitors.Only(Monitors.Primary720))!.Value;

            Assert.Equal(1500, moved.Width);
            Assert.Equal(900, moved.Height);
        }
    }

    internal static class MonitorListExtensions
    {
        public static MonitorInfo[] ToArrayOf(this System.Collections.Generic.IReadOnlyList<MonitorInfo> list)
        {
            var a = new MonitorInfo[list.Count];
            for (int i = 0; i < a.Length; i++) a[i] = list[i];
            return a;
        }
    }
}
