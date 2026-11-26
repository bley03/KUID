using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class PeekHotkeyTests
    {
        [Fact]
        public void Default_is_Ctrl_Alt_Space_and_is_valid()
        {
            var d = PeekHotkey.Default;
            Assert.True(d.IsValid);
            Assert.Equal("Ctrl+Alt+Space", d.Format());
            Assert.Equal("Ctrl + Alt + Espacio", d.Display());
            Assert.Equal(0x20, d.VirtualKey);
        }

        [Theory]
        [InlineData("Ctrl+Alt+Space", true, true, false, false, "Space")]
        [InlineData("ctrl + shift + p", true, false, true, false, "P")]
        [InlineData("Win+Space", false, false, false, true, "Space")]
        [InlineData("Alt+F9", false, true, false, false, "F9")]
        [InlineData("Control+Espacio", true, false, false, false, "Space")]
        [InlineData("Ctrl+`", true, false, false, false, "Backtick")]
        [InlineData("Shift+Alt+Ctrl+Win+7", true, true, true, true, "7")]
        public void Valid_text_is_parsed_regardless_of_case_spacing_and_order(string text, bool ctrl, bool alt, bool shift, bool win, string key)
        {
            Assert.True(PeekHotkey.TryParse(text, out var hk));
            Assert.Equal(new PeekHotkey(ctrl, alt, shift, win, key), hk);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("Space")]            // sin modificador
        [InlineData("Ctrl+Alt")]         // sin tecla principal
        [InlineData("Ctrl+A+B")]         // dos teclas principales
        [InlineData("Ctrl+Ctrl+A")]      // modificador repetido
        [InlineData("Ctrl+Tab")]         // tecla no admitida
        [InlineData("Ctrl++A")]          // pieza vacía
        public void Invalid_text_is_rejected(string? text) =>
            Assert.False(PeekHotkey.TryParse(text, out _));

        [Fact]
        public void Format_then_parse_round_trips_every_modifier_combination()
        {
            foreach (var key in new[] { "Space", "A", "Z", "0", "9", "F1", "F12", "Backtick" })
            for (int mask = 1; mask < 16; mask++)
            {
                var hk = new PeekHotkey((mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0, (mask & 8) != 0, key);
                Assert.True(PeekHotkey.TryParse(hk.Format(), out var back), hk.Format());
                Assert.Equal(hk, back);
            }
        }

        [Fact]
        public void Resolve_falls_back_to_the_default_for_garbage()
        {
            Assert.Equal(PeekHotkey.Default, PeekHotkey.ResolveOrDefault("nada"));
            Assert.Equal(PeekHotkey.Default, PeekHotkey.ResolveOrDefault(null));
            Assert.Equal(new PeekHotkey(false, true, false, false, "F9"), PeekHotkey.ResolveOrDefault("Alt+F9"));
        }

        [Fact]
        public void Modifiers_must_match_exactly()
        {
            var hk = PeekHotkey.Default;                       // Ctrl+Alt
            Assert.True(hk.ModifiersMatch(true, true, false, false));
            Assert.False(hk.ModifiersMatch(true, true, true, false));   // con Shift de más no dispara
            Assert.False(hk.ModifiersMatch(true, false, false, false));
            Assert.False(hk.ModifiersMatch(false, false, false, false));
        }

        [Fact]
        public void Virtual_key_codes_match_windows()
        {
            Assert.Equal(0x41, new PeekHotkey(true, false, false, false, "A").VirtualKey);
            Assert.Equal(0x5A, new PeekHotkey(true, false, false, false, "Z").VirtualKey);
            Assert.Equal(0x30, new PeekHotkey(true, false, false, false, "0").VirtualKey);
            Assert.Equal(0x70, new PeekHotkey(true, false, false, false, "F1").VirtualKey);
            Assert.Equal(0x7B, new PeekHotkey(true, false, false, false, "F12").VirtualKey);
            Assert.Equal(0xC0, new PeekHotkey(true, false, false, false, "Backtick").VirtualKey);
            Assert.Equal(0,    new PeekHotkey(true, false, false, false, "Tab").VirtualKey);
        }

        [Fact]
        public void Display_parts_split_into_individual_keycaps()
        {
            Assert.Equal(new[] { "Ctrl", "Shift", "P" }, PeekHotkey.ResolveOrDefault("Ctrl+Shift+P").DisplayParts());
            Assert.Equal(new[] { "Ctrl", "Alt", "Espacio" }, PeekHotkey.Default.DisplayParts());
        }

        [Fact]
        public void Token_lookup_accepts_names_and_rejects_the_rest()
        {
            Assert.Equal("Space", PeekHotkey.TokenForKey("space"));
            Assert.Equal("F5",    PeekHotkey.TokenForKey("f5"));
            Assert.Null(PeekHotkey.TokenForKey("Tab"));
            Assert.Null(PeekHotkey.TokenForKey(null));
        }
    }
}
