using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class BehaviorModesTests
    {
        [Theory]
        [InlineData("Ghost", "Ghost")]
        [InlineData("  ghost ", "Ghost")]
        [InlineData("CLEANTITLE", "CleanTitle")]
        [InlineData("Normal", "Normal")]
        [InlineData("algo raro", "Normal")]
        [InlineData("", "Normal")]
        [InlineData(null, "Normal")]
        public void RestMode_is_normalized_and_unknown_values_fall_back_to_Normal(string? input, string expected) =>
            Assert.Equal(expected, RestModes.Norm(input));

        [Fact]
        public void Rest_delay_is_clamped_and_invalid_values_fall_back_to_the_default()
        {
            Assert.Equal(0.0, RestModes.ClampRestDelay(0.0));             // 0 = al instante
            Assert.Equal(0.0, RestModes.ClampRestDelay(-5));
            Assert.Equal(RestModes.MaxRestDelay, RestModes.ClampRestDelay(99));
            Assert.Equal(3.5, RestModes.ClampRestDelay(3.5));
            Assert.Equal(RestModes.DefaultRestDelay, RestModes.ClampRestDelay(double.NaN));
            Assert.Equal(1.2, RestModes.DefaultRestDelay);                // el valor fijo de antes
        }

        [Fact]
        public void Ghost_opacity_is_clamped_between_invisible_and_the_maximum()
        {
            Assert.Equal(0.0, RestModes.ClampGhost(0.0));                 // 0 = invisible permitido
            Assert.Equal(0.0, RestModes.ClampGhost(-3));
            Assert.Equal(RestModes.MaxGhostOpacity, RestModes.ClampGhost(1.0));
            Assert.Equal(0.4, RestModes.ClampGhost(0.4));
            Assert.Equal(RestModes.DefaultGhostOpacity, RestModes.ClampGhost(double.NaN));
            Assert.Equal(RestModes.DefaultGhostOpacity, RestModes.ClampGhost(double.PositiveInfinity));
        }

        [Theory]
        [InlineData(0.0,   true,  true)]
        [InlineData(0.01,  true,  true)]
        [InlineData(0.04,  true,  false)]
        [InlineData(0.05,  false, false)]
        [InlineData(0.20,  false, false)]
        public void Ghost_watches_the_cursor_below_the_hit_test_floor_and_is_invisible_near_zero(double rest, bool watch, bool invisible)
        {
            Assert.Equal(watch,     RestModes.NeedsCursorWatch(rest));
            Assert.Equal(invisible, RestModes.IsInvisible(rest));
        }

        [Theory]
        [InlineData("lift", "Lift")]
        [InlineData("POP", "Pop")]
        [InlineData("tilt", "Tilt")]
        [InlineData("none", "None")]
        [InlineData("Zoom", "Zoom")]
        [InlineData("???", "Zoom")]
        [InlineData(null, "Zoom")]
        public void Hover_animation_is_normalized_with_Zoom_as_default(string? input, string expected) =>
            Assert.Equal(expected, IconAnimationModes.NormHover(input));

        [Theory]
        [InlineData("bounce", "Bounce")]
        [InlineData("RIPPLE", "Ripple")]
        [InlineData("none", "None")]
        [InlineData("Pulse", "Pulse")]
        [InlineData("???", "Pulse")]
        [InlineData(null, "Pulse")]
        public void Launch_animation_is_normalized_with_Pulse_as_default(string? input, string expected) =>
            Assert.Equal(expected, IconAnimationModes.NormLaunch(input));

        [Theory]
        [InlineData("path", "Path")]
        [InlineData(" NAME ", "Name")]
        [InlineData("none", "None")]
        [InlineData("", "")]
        [InlineData("otro", "")]
        [InlineData(null, "")]
        public void Tooltip_mode_is_normalized_and_unknown_means_unset(string? input, string expected) =>
            Assert.Equal(expected, IconTooltipModes.Norm(input));

        [Fact]
        public void Tooltip_mode_falls_back_to_the_legacy_checkbox_only_when_nothing_was_chosen()
        {
            Assert.Equal("Path", IconTooltipModes.Resolve("", null));          // instalación nueva
            Assert.Equal("Path", IconTooltipModes.Resolve(null, true));
            Assert.Equal("Name", IconTooltipModes.Resolve("", false));         // casilla antigua desactivada = solo nombre
            Assert.Equal("None", IconTooltipModes.Resolve("None", false));     // lo elegido gana al ajuste antiguo
            Assert.Equal("Path", IconTooltipModes.Resolve("Path", false));
        }

        [Fact]
        public void Tooltip_text_depends_on_the_mode_and_never_returns_empty_text()
        {
            Assert.Equal(@"C:\x\a.url", IconTooltipModes.TextFor("Path", "A", @"C:\x\a.url"));
            Assert.Equal("A",           IconTooltipModes.TextFor("Path", "A", ""));    // sin ruta: el nombre
            Assert.Equal("A",           IconTooltipModes.TextFor("Name", "A", @"C:\x\a.url"));
            Assert.Null(IconTooltipModes.TextFor("None", "A", @"C:\x\a.url"));
            Assert.Null(IconTooltipModes.TextFor("Name", "", @"C:\x\a.url"));
            Assert.Null(IconTooltipModes.TextFor("Path", null, null));
        }

        [Fact]
        public void Hover_targets_match_each_mode_and_None_means_no_movement()
        {
            Assert.Equal((1.10, 0.0, 0.0),  IconAnimationModes.HoverTarget("Zoom"));
            Assert.Equal((1.06, -4.0, 0.0), IconAnimationModes.HoverTarget("Lift"));
            Assert.Equal((1.18, 0.0, 0.0),  IconAnimationModes.HoverTarget("Pop"));
            Assert.Equal((1.06, 0.0, -6.0), IconAnimationModes.HoverTarget("Tilt"));
            Assert.Equal((1.00, 0.0, 0.0),  IconAnimationModes.HoverTarget("None"));
        }
    }
}
