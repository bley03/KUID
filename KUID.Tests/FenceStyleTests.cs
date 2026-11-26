using System.Collections.Generic;
using KUID.Models;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class FenceStyleTests
    {
        private static FenceData Styled(string bg, string border = "#FFFFFFFF", string title = "#FF000000",
                                        double w = 545, double h = 140, double opacity = 1.0,
                                        IconSize icons = IconSize.Medium, FenceMode mode = FenceMode.Static,
                                        bool collapsed = false, bool showTitle = true)
            => new FenceData
            {
                BackgroundColor = bg, BorderColor = border, TitleColor = title,
                Width = w, Height = h, Opacity = opacity, IconSize = icons, Mode = mode,
                IsCollapsed = collapsed, ShowTitle = showTitle
            };

        // ── Herencia ────────────────────────────────────────────────────────
        [Fact]
        public void With_no_fences_there_is_nothing_to_inherit()
        {
            Assert.Null(FenceStyleInheritance.DominantStyle(new List<FenceData>()));
        }

        [Fact]
        public void A_new_fence_copies_colors_size_and_icons_from_the_existing_ones()
        {
            // El caso de la captura de pantalla: dos paneles con el mismo estilo propio.
            var existing = new List<FenceData>
            {
                Styled("#FF000000", border: "#FFFFFFFF", w: 545, h: 140, icons: IconSize.Large),
                Styled("#FF000000", border: "#FFFFFFFF", w: 545, h: 140, icons: IconSize.Large),
            };

            var style = FenceStyleInheritance.DominantStyle(existing)!;

            Assert.Equal("#FF000000", style.BackgroundColor);
            Assert.Equal("#FFFFFFFF", style.BorderColor);
            Assert.Equal(545, style.Width);
            Assert.Equal(140, style.Height);
            Assert.Equal(IconSize.Large, style.IconSize);
        }

        [Fact]
        public void The_most_common_style_wins_over_a_single_odd_panel()
        {
            var existing = new List<FenceData>
            {
                Styled("#FF000000"), Styled("#FF000000"), Styled("#FFFF0000"),
            };

            Assert.Equal("#FF000000", FenceStyleInheritance.DominantStyle(existing)!.BackgroundColor);
        }

        [Fact]
        public void On_a_tie_the_most_recent_panel_wins()
        {
            var existing = new List<FenceData> { Styled("#FF111111"), Styled("#FF222222") };

            Assert.Equal("#FF222222", FenceStyleInheritance.DominantStyle(existing)!.BackgroundColor);
        }

        [Fact]
        public void Color_comparison_ignores_case_and_surrounding_spaces()
        {
            var existing = new List<FenceData>
            {
                Styled("#ff0a0a18"), Styled(" #FF0A0A18 "), Styled("#FF999999"),
            };

            Assert.Equal("#FF0A0A18", FenceStyleInheritance.DominantStyle(existing)!.BackgroundColor.Trim().ToUpperInvariant());
        }

        [Fact]
        public void Collapsed_panels_do_not_vote_for_the_size()
        {
            // Un panel colapsado mide solo su barra de título: no es su tamaño real.
            var existing = new List<FenceData>
            {
                Styled("#FF000000", w: 400, h: 300),
                Styled("#FF000000", w: 400, h: 30, collapsed: true),
                Styled("#FF000000", w: 400, h: 30, collapsed: true),
            };

            var style = FenceStyleInheritance.DominantStyle(existing)!;

            Assert.Equal(400, style.Width);
            Assert.Equal(300, style.Height);
        }

        [Fact]
        public void If_every_panel_is_collapsed_the_default_size_is_used()
        {
            var existing = new List<FenceData> { Styled("#FF000000", h: 30, collapsed: true) };

            var style = FenceStyleInheritance.DominantStyle(existing)!;

            Assert.Equal(new FenceData().Width, style.Width);
            Assert.Equal(new FenceData().Height, style.Height);
            Assert.Equal("#FF000000", style.BackgroundColor);   // el color sí se hereda
        }

        [Fact]
        public void The_size_is_voted_only_within_the_winning_style()
        {
            var existing = new List<FenceData>
            {
                Styled("#FF000000", w: 500, h: 100),
                Styled("#FF000000", w: 500, h: 100),
                Styled("#FFFF0000", w: 100, h: 900),
                Styled("#FFFF0000", w: 100, h: 900),
                Styled("#FFFF0000", w: 100, h: 900),
            };

            var style = FenceStyleInheritance.DominantStyle(existing)!;

            Assert.Equal("#FFFF0000", style.BackgroundColor);
            Assert.Equal(100, style.Width);
            Assert.Equal(900, style.Height);
        }

        [Fact]
        public void Title_position_and_shortcuts_are_not_part_of_the_style()
        {
            var a = Styled("#FF000000"); a.Title = "APPS DIARIAS"; a.X = 10; a.Y = 20; a.IsLocked = true;
            a.Shortcuts.Add(new ShortcutData { Name = "x", Path = "x.exe" });
            var b = Styled("#FF000000"); b.Title = "JUEGOS"; b.X = 900; b.Y = 700;

            // Mismo estilo visual => un único grupo, aunque difieran en todo lo demás.
            var style = FenceStyleInheritance.DominantStyle(new List<FenceData> { a, b })!;

            Assert.Equal("#FF000000", style.BackgroundColor);
        }

        [Fact]
        public void An_invalid_inherited_value_is_repaired_instead_of_copied()
        {
            var broken = Styled("banana", w: -5, h: 99999, opacity: 7);

            var style = FenceStyleInheritance.DominantStyle(new List<FenceData> { broken })!;

            Assert.Equal("#D20A0A18", style.BackgroundColor);   // color ilegible -> el de fábrica
            Assert.True(style.Opacity <= 1.0);
            Assert.True(style.Width >= LayoutValidator.MinWidth);
            Assert.True(style.Height <= LayoutValidator.MaxSize);
        }

        // ── Valores por defecto (sin paneles o con la herencia desactivada) ──
        [Fact]
        public void The_fallback_style_matches_what_new_fences_always_got()
        {
            var settings = new AppSettings { DefaultBackground = "#FF123456", DefaultMode = FenceMode.AutoRoll, DefaultIconSize = IconSize.Large };

            var style = FenceStyle.FromSettings(settings);

            var factory = new FenceData();
            Assert.Equal("#FF123456", style.BackgroundColor);
            Assert.Equal(FenceMode.AutoRoll, style.Mode);
            Assert.Equal(IconSize.Large, style.IconSize);
            Assert.Equal(factory.Width, style.Width);
            Assert.Equal(factory.Height, style.Height);
            Assert.Equal(factory.BorderColor, style.BorderColor);
            Assert.Equal(factory.TitleColor, style.TitleColor);
            Assert.Equal(factory.Opacity, style.Opacity);
        }

        [Fact]
        public void Inheriting_the_style_is_enabled_by_default()
        {
            Assert.True(new AppSettings().InheritStyleForNewFences);
        }

        // ── Botones de la barra de título ───────────────────────────────────
        [Fact]
        public void Title_buttons_respect_the_users_preferences_when_the_title_is_visible()
        {
            var prefs = new TitleButtons(Lock: false, Pin: false, Collapse: false, Settings: true, Delete: true);

            var v = TitleButtons.Resolve(showTitle: true, prefs);

            Assert.Equal(prefs, v);   // el caso de la captura: solo ajustes y eliminar
        }

        [Fact]
        public void Hiding_the_title_hides_the_four_title_buttons_but_delete_follows_its_preference()
        {
            var all = new TitleButtons(true, true, true, true, true);

            var v = TitleButtons.Resolve(showTitle: false, all);

            Assert.False(v.Lock);
            Assert.False(v.Pin);
            Assert.False(v.Collapse);
            Assert.False(v.Settings);
            Assert.True(v.Delete);
        }

        [Fact]
        public void Showing_the_title_again_never_resurrects_a_button_the_user_turned_off()
        {
            // Regresión: ApplyShowTitle forzaba visibles candado/pin/minimizar/ajustes.
            var prefs = new TitleButtons(false, false, false, true, true);

            var hidden = TitleButtons.Resolve(false, prefs);
            var shownAgain = TitleButtons.Resolve(true, prefs);

            Assert.False(hidden.Lock);
            Assert.False(shownAgain.Lock);
            Assert.False(shownAgain.Pin);
            Assert.False(shownAgain.Collapse);
            Assert.True(shownAgain.Settings);
        }
    }
}
