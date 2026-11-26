using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class ColorMathTests
    {
        // ── Parseo ──────────────────────────────────────────────────────────
        [Fact]
        public void Parses_the_four_hex_formats_with_or_without_hash_and_spaces()
        {
            Assert.True(ColorMath.TryParseHex("#99112233", out var a));
            Assert.Equal(new Argb(0x99, 0x11, 0x22, 0x33), a);

            Assert.True(ColorMath.TryParseHex(" #112233 ", out var b));
            Assert.Equal(new Argb(0xFF, 0x11, 0x22, 0x33), b);

            Assert.True(ColorMath.TryParseHex("#8ABC", out var c));
            Assert.Equal(new Argb(0x88, 0xAA, 0xBB, 0xCC), c);

            Assert.True(ColorMath.TryParseHex("f0a", out var d));
            Assert.Equal(new Argb(0xFF, 0xFF, 0x00, 0xAA), d);
        }

        [Fact]
        public void Rejects_text_that_is_not_a_hex_color()
        {
            Assert.False(ColorMath.TryParseHex(null, out _));
            Assert.False(ColorMath.TryParseHex("", out _));
            Assert.False(ColorMath.TryParseHex("banana", out _));
            Assert.False(ColorMath.TryParseHex("#12345", out _));      // 5 dígitos
            Assert.False(ColorMath.TryParseHex("#FF285B9CF6", out _)); // 10 dígitos: el "fallback" roto de antes
            Assert.False(ColorMath.TryParseHex("#GG0000", out _));
        }

        [Fact]
        public void ToHex_is_uppercase_AARRGGBB()
        {
            Assert.Equal("#1A0A0B0C", new Argb(0x1A, 0x0A, 0x0B, 0x0C).ToHex());
        }

        // ── Opacidad independiente del color ────────────────────────────────
        [Fact]
        public void ToAlpha_rounds_and_clamps()
        {
            Assert.Equal((byte)0, ColorMath.ToAlpha(0));
            Assert.Equal((byte)255, ColorMath.ToAlpha(1));
            Assert.Equal((byte)0x1A, ColorMath.ToAlpha(0.10));    // 10 %
            Assert.Equal((byte)0x99, ColorMath.ToAlpha(0.60));    // 60 %
            Assert.Equal((byte)0, ColorMath.ToAlpha(-5));
            Assert.Equal((byte)255, ColorMath.ToAlpha(7));
            Assert.Equal((byte)255, ColorMath.ToAlpha(double.NaN));
        }

        [Fact]
        public void WithOpacity_changes_only_the_alpha()
        {
            Assert.Equal("#1A1E1E2E", ColorMath.WithOpacity("#CC1E1E2E", 0.10));
            Assert.Equal("#FF1E1E2E", ColorMath.WithOpacity("#1E1E2E", 1.0));
        }

        [Fact]
        public void WithOpacity_leaves_text_that_is_not_hex_untouched()
        {
            Assert.Equal("Red", ColorMath.WithOpacity("Red", 0.5));
        }

        [Fact]
        public void Picking_a_swatch_or_theme_keeps_the_opacity_the_user_chose()
        {
            // Regresión: las muestras traen su propio alfa (CC, E8, 99...) y movían la opacidad.
            double userOpacity = 0.10;
            foreach (var swatch in new[] { "#CC1E1E2E", "#E8060614", "#99000000", "#FF5B9CF6" })
            {
                string applied = ColorMath.WithOpacity(swatch, userOpacity);
                Assert.Equal(ColorMath.ToAlpha(userOpacity), (byte)(ColorMath.OpacityOf(applied) * 255 + 0.5));
            }
        }

        [Fact]
        public void OpacityOf_reads_the_alpha_channel()
        {
            Assert.Equal(1.0, ColorMath.OpacityOf("#FF000000"));
            Assert.Equal(0.0, ColorMath.OpacityOf("#00000000"));
            Assert.Equal(0.5, ColorMath.OpacityOf("banana", 0.5));
        }

        [Fact]
        public void The_background_alpha_floor_respects_any_user_opacity_above_it()
        {
            // Regresión: al cargar se forzaba el alfa a 0xD2 (82 %), anulando el 10 % elegido.
            Assert.Equal(ColorMath.ToAlpha(0.10), ColorMath.FloorBackgroundAlpha(ColorMath.ToAlpha(0.10)));
            Assert.Equal((byte)0xFF, ColorMath.FloorBackgroundAlpha(0xFF));
            Assert.Equal((byte)0x40, ColorMath.FloorBackgroundAlpha(0x40));
        }

        [Fact]
        public void The_background_alpha_floor_only_lifts_values_that_would_make_the_panel_unclickable()
        {
            Assert.Equal(ColorMath.MinBackgroundAlpha, ColorMath.FloorBackgroundAlpha(0));
            Assert.Equal(ColorMath.MinBackgroundAlpha, ColorMath.FloorBackgroundAlpha(3));
            Assert.True(ColorMath.MinBackgroundAlpha < ColorMath.ToAlpha(0.10));   // el 10 % del slider queda por encima
        }

        // ── Borde de fábrica (sigue al acento) vs. borde elegido por el usuario ──
        [Fact]
        public void Only_the_factory_border_follows_the_windows_accent()
        {
            Assert.True(ColorMath.IsFactoryBorder("#285B9CF6"));
            Assert.True(ColorMath.IsFactoryBorder("#285b9cf6"));
            Assert.True(ColorMath.IsFactoryBorder("  #285B9CF6 "));

            Assert.False(ColorMath.IsFactoryBorder("#FFFFFFFF"));   // el blanco del usuario NO debe pisarse
            Assert.False(ColorMath.IsFactoryBorder("#285B9CF7"));
            Assert.False(ColorMath.IsFactoryBorder(null));
            Assert.False(ColorMath.IsFactoryBorder("banana"));
        }

        [Fact]
        public void The_old_broken_fallback_was_not_even_a_valid_color_but_the_factory_one_is()
        {
            Assert.False(ColorMath.TryParseHex("#FF285B9CF6", out _));
            Assert.True(ColorMath.TryParseHex(ColorMath.FactoryBorderColor, out _));
        }

        // ── HSV ─────────────────────────────────────────────────────────────
        [Fact]
        public void Rgb_to_hsv_and_back_returns_the_same_color()
        {
            int step = 15;
            for (int r = 0; r <= 255; r += step)
                for (int g = 0; g <= 255; g += step)
                    for (int b = 0; b <= 255; b += step)
                    {
                        ColorMath.RgbToHsv((byte)r, (byte)g, (byte)b, out var h, out var s, out var v);
                        ColorMath.HsvToRgb(h, s, v, out var r2, out var g2, out var b2);
                        Assert.True(System.Math.Abs(r - r2) <= 1 && System.Math.Abs(g - g2) <= 1 && System.Math.Abs(b - b2) <= 1,
                                    $"({r},{g},{b}) -> ({r2},{g2},{b2})");
                    }
        }

        [Fact]
        public void Black_and_greys_have_no_saturation_and_black_has_no_brightness()
        {
            ColorMath.RgbToHsv(0, 0, 0, out _, out var s, out var v);
            Assert.Equal(0.0, s);
            Assert.Equal(0.0, v);

            ColorMath.RgbToHsv(128, 128, 128, out _, out var s2, out _);
            Assert.Equal(0.0, s2);
        }

        [Fact]
        public void Full_brightness_wheel_colors_always_reach_255_in_some_channel()
        {
            // El selector dibuja la rueda siempre a brillo máximo para que se vea aunque el color sea negro.
            for (double hue = 0; hue < 360; hue += 7)
            {
                ColorMath.HsvToRgb(hue, 1.0, 1.0, out var r, out var g, out var b);
                Assert.Equal((byte)255, System.Math.Max(r, System.Math.Max(g, b)));
            }
        }

        [Fact]
        public void Primary_hues_map_to_the_expected_colors()
        {
            ColorMath.HsvToRgb(0, 1, 1, out var r, out var g, out var b);
            Assert.Equal(((byte)255, (byte)0, (byte)0), (r, g, b));

            ColorMath.HsvToRgb(120, 1, 1, out r, out g, out b);
            Assert.Equal(((byte)0, (byte)255, (byte)0), (r, g, b));

            ColorMath.HsvToRgb(240, 1, 1, out r, out g, out b);
            Assert.Equal(((byte)0, (byte)0, (byte)255), (r, g, b));
        }
    }
}
