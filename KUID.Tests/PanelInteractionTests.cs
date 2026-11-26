using System;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class PanelInteractionTests
    {
        private sealed class FakeClock
        {
            public DateTime Now = new DateTime(2026, 11, 8, 12, 0, 0, DateTimeKind.Utc);
            public DateTime Read() => Now;
        }

        [Fact]
        public void A_new_panel_has_nothing_in_progress()
        {
            var p = new PanelInteraction();

            Assert.False(p.IsBusy);
            Assert.Equal(InteractionKind.None, p.Active);
        }

        [Fact]
        public void Begin_and_End_toggle_an_operation()
        {
            var p = new PanelInteraction();

            Assert.True(p.Begin(InteractionKind.Moving));
            Assert.True(p.Has(InteractionKind.Moving));
            Assert.True(p.IsBusy);

            p.End(InteractionKind.Moving);
            Assert.False(p.Has(InteractionKind.Moving));
            Assert.False(p.IsBusy);
        }

        [Fact]
        public void Moving_resizing_and_dragging_items_are_mutually_exclusive()
        {
            var p = new PanelInteraction();
            p.Begin(InteractionKind.Moving);

            Assert.False(p.Begin(InteractionKind.Resizing));
            Assert.False(p.Begin(InteractionKind.DraggingItems));
            Assert.Equal(InteractionKind.Moving, p.Active);

            p.End(InteractionKind.Moving);
            Assert.True(p.Begin(InteractionKind.Resizing));
            Assert.False(p.Begin(InteractionKind.Moving));
            Assert.False(p.Begin(InteractionKind.DraggingItems));
        }

        [Fact]
        public void The_context_menu_can_coexist_with_any_other_operation()
        {
            var p = new PanelInteraction();
            p.Begin(InteractionKind.Moving);

            Assert.True(p.Begin(InteractionKind.ContextMenu));
            Assert.Equal(InteractionKind.Moving | InteractionKind.ContextMenu, p.Active);

            p.End(InteractionKind.Moving);
            Assert.True(p.IsBusy);   // el menú sigue abierto
            p.End(InteractionKind.ContextMenu);
            Assert.False(p.IsBusy);
        }

        [Fact]
        public void Begin_is_idempotent_and_End_of_something_inactive_is_harmless()
        {
            var p = new PanelInteraction();

            Assert.True(p.Begin(InteractionKind.DraggingItems));
            Assert.True(p.Begin(InteractionKind.DraggingItems));   // evento repetido
            p.End(InteractionKind.DraggingItems);
            p.End(InteractionKind.DraggingItems);                  // fin repetido o sin inicio
            p.End(InteractionKind.Resizing);

            Assert.False(p.IsBusy);
        }

        [Fact]
        public void Begin_none_is_rejected()
        {
            Assert.False(new PanelInteraction().Begin(InteractionKind.None));
        }

        [Fact]
        public void Set_maps_the_old_boolean_style()
        {
            var p = new PanelInteraction();

            p.Set(InteractionKind.Moving, true);
            Assert.True(p.Has(InteractionKind.Moving));

            p.Set(InteractionKind.Moving, false);
            Assert.False(p.Has(InteractionKind.Moving));
        }

        // ── Vigilante: un fin perdido no bloquea el panel para siempre ─────
        [Fact]
        public void A_lost_end_event_expires_so_the_panel_is_never_blocked_forever()
        {
            var clock = new FakeClock();
            var p = new PanelInteraction(clock.Read);
            p.Begin(InteractionKind.DraggingItems);

            clock.Now += PanelInteraction.MaxAgeOf(InteractionKind.DraggingItems) + TimeSpan.FromSeconds(1);

            Assert.False(p.Has(InteractionKind.DraggingItems));
            Assert.False(p.IsBusy);
            Assert.True(p.Begin(InteractionKind.Moving));   // y ya se puede empezar otra cosa
        }

        [Fact]
        public void An_operation_that_is_still_within_its_time_limit_stays_active()
        {
            var clock = new FakeClock();
            var p = new PanelInteraction(clock.Read);
            p.Begin(InteractionKind.Resizing);

            clock.Now += TimeSpan.FromMinutes(1);   // un redimensionado largo pero legítimo

            Assert.True(p.Has(InteractionKind.Resizing));
            Assert.True(p.IsBusy);
        }

        [Fact]
        public void The_context_menu_has_a_longer_limit_than_a_drag()
        {
            Assert.True(PanelInteraction.MaxAgeOf(InteractionKind.ContextMenu) > PanelInteraction.MaxAgeOf(InteractionKind.Moving));
        }

        [Fact]
        public void Only_the_stale_operation_expires_not_the_others()
        {
            var clock = new FakeClock();
            var p = new PanelInteraction(clock.Read);
            p.Begin(InteractionKind.ContextMenu);
            p.Begin(InteractionKind.Moving);

            clock.Now += PanelInteraction.MaxAgeOf(InteractionKind.Moving) + TimeSpan.FromSeconds(1);

            Assert.False(p.Has(InteractionKind.Moving));
            Assert.True(p.Has(InteractionKind.ContextMenu));
        }

        [Fact]
        public void Reset_clears_everything()
        {
            var p = new PanelInteraction();
            p.Begin(InteractionKind.Moving);
            p.Begin(InteractionKind.ContextMenu);

            p.Reset();

            Assert.False(p.IsBusy);
        }

        [Fact]
        public void A_full_resize_cycle_leaves_the_panel_free_to_auto_collapse()
        {
            var p = new PanelInteraction();

            Assert.False(p.IsBusy);                   // antes: puede colapsarse
            p.Begin(InteractionKind.Resizing);
            Assert.True(p.IsBusy);                    // durante: no
            p.End(InteractionKind.Resizing);
            Assert.False(p.IsBusy);                   // después: vuelve a poder
        }
    }
}
