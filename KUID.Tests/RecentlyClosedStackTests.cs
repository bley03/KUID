using KUID.Models;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class RecentlyClosedStackTests
    {
        private static FenceData F(string title) => new FenceData { Title = title };

        [Fact]
        public void The_most_recently_closed_comes_back_first()
        {
            var s = new RecentlyClosedStack<FenceData>(5);
            s.Push(F("A")); s.Push(F("B")); s.Push(F("C"));

            Assert.Equal("C", s.Pop()!.Title);
            Assert.Equal("B", s.Pop()!.Title);
            Assert.Equal("A", s.Pop()!.Title);
            Assert.Null(s.Pop());
        }

        [Fact]
        public void The_oldest_is_dropped_when_the_capacity_is_exceeded()
        {
            var s = new RecentlyClosedStack<FenceData>(2);
            s.Push(F("A")); s.Push(F("B")); s.Push(F("C"));

            Assert.Equal(2, s.Count);
            Assert.Equal("C", s.Pop()!.Title);
            Assert.Equal("B", s.Pop()!.Title);
            Assert.Null(s.Pop());   // A se descartó
        }

        [Fact]
        public void Peek_does_not_remove_and_an_empty_stack_returns_null()
        {
            var s = new RecentlyClosedStack<FenceData>(3);
            Assert.Null(s.Peek());

            s.Push(F("A"));
            Assert.Equal("A", s.Peek()!.Title);
            Assert.Equal(1, s.Count);
        }

        [Fact]
        public void Clear_empties_the_stack()
        {
            var s = new RecentlyClosedStack<FenceData>(3);
            s.Push(F("A")); s.Clear();

            Assert.Equal(0, s.Count);
            Assert.Null(s.Pop());
        }

        [Fact]
        public void A_restored_panel_keeps_its_shortcuts_and_style_in_the_snapshot()
        {
            var data = F("JUEGOS"); data.BackgroundColor = "#FF000000"; data.Width = 545;
            data.Shortcuts.Add(new ShortcutData { Name = "Steam", Path = "steam.exe" });
            var s = new RecentlyClosedStack<FenceData>(3);
            s.Push(data);

            var back = s.Pop()!;

            Assert.Equal("JUEGOS", back.Title);
            Assert.Equal(545, back.Width);
            Assert.Equal("Steam", back.Shortcuts[0].Name);
        }

        [Fact]
        public void A_non_positive_capacity_still_keeps_one()
        {
            var s = new RecentlyClosedStack<FenceData>(0);
            s.Push(F("A")); s.Push(F("B"));

            Assert.Equal(1, s.Count);
            Assert.Equal("B", s.Pop()!.Title);
        }
    }
}
