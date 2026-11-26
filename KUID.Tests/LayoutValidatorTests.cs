using System;
using System.Collections.Generic;
using KUID.Models;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class LayoutValidatorTests
    {
        [Fact]
        public void A_default_fence_needs_no_repairs()
        {
            var list = new List<FenceData> { new FenceData() };
            Assert.Equal(0, LayoutValidator.SanitizeFences(list));
        }

        [Fact]
        public void Non_finite_coordinates_and_sizes_fall_back_to_defaults()
        {
            var f = new FenceData { X = double.NaN, Y = double.PositiveInfinity, Width = double.NaN, Height = 0 };
            var notes = new List<string>();

            int repairs = LayoutValidator.SanitizeFence(f, notes);

            Assert.Equal(4, repairs);
            Assert.Equal(100, f.X);
            Assert.Equal(100, f.Y);
            Assert.Equal(280, f.Width);
            Assert.Equal(320, f.Height);
            Assert.Equal(4, notes.Count);
        }

        [Fact]
        public void Negative_coordinates_are_valid_for_monitors_to_the_left_or_above()
        {
            var f = new FenceData { X = -1500, Y = -300 };
            Assert.Equal(0, LayoutValidator.SanitizeFence(f));
            Assert.Equal(-1500, f.X);
        }

        [Fact]
        public void Absurd_values_are_clamped_not_discarded()
        {
            var f = new FenceData { X = 1e9, Width = 5, Height = 1e9, Opacity = 0 };
            LayoutValidator.SanitizeFence(f);

            Assert.Equal(LayoutValidator.MaxCoordinate, f.X);
            Assert.Equal(LayoutValidator.MinWidth, f.Width);
            Assert.Equal(LayoutValidator.MaxSize, f.Height);
            Assert.Equal(LayoutValidator.MinOpacity, f.Opacity);   // un panel con opacidad 0 sería "perdido"
        }

        [Fact]
        public void Invalid_colors_are_replaced_but_valid_ones_are_kept()
        {
            var f = new FenceData { BackgroundColor = "banana", BorderColor = "#FF00FF", TitleColor = "" };
            LayoutValidator.SanitizeFence(f);

            Assert.Equal("#D20A0A18", f.BackgroundColor);
            Assert.Equal("#FF00FF", f.BorderColor);
            Assert.Equal("#FF0C0C1E", f.TitleColor);
        }

        [Fact]
        public void Invalid_enums_fall_back_to_defaults()
        {
            var f = new FenceData { Mode = (FenceMode)99, IconSize = (IconSize)7 };
            LayoutValidator.SanitizeFence(f);

            Assert.Equal(FenceMode.Static, f.Mode);
            Assert.Equal(IconSize.Medium, f.IconSize);
        }

        [Fact]
        public void Shortcuts_without_path_are_removed_and_missing_names_are_derived()
        {
            var f = new FenceData();
            f.Shortcuts.Add(new ShortcutData { Name = "", Path = "foo.txt" });
            f.Shortcuts.Add(new ShortcutData { Name = "x", Path = "  " });

            LayoutValidator.SanitizeFence(f);

            var sc = Assert.Single(f.Shortcuts);
            Assert.Equal("foo", sc.Name);
        }

        [Fact]
        public void A_folder_portal_without_a_path_becomes_a_normal_fence()
        {
            var f = new FenceData { IsFolderPortal = true, FolderPortalPath = null };
            LayoutValidator.SanitizeFence(f);
            Assert.False(f.IsFolderPortal);
        }

        [Fact]
        public void Null_entries_are_removed_from_the_list()
        {
            var list = new List<FenceData> { new FenceData(), null!, new FenceData() };
            LayoutValidator.SanitizeFences(list);
            Assert.Equal(2, list.Count);
        }

        [Fact]
        public void Tab_group_active_index_is_clamped_to_the_existing_tabs()
        {
            var g = new TabGroupData { ActiveTabIndex = 9, Tabs = { new FenceData(), new FenceData() } };
            LayoutValidator.SanitizeGroups(new List<TabGroupData> { g });
            Assert.Equal(1, g.ActiveTabIndex);

            var empty = new TabGroupData { ActiveTabIndex = 3 };
            LayoutValidator.SanitizeGroups(new List<TabGroupData> { empty });
            Assert.Equal(0, empty.ActiveTabIndex);
        }

        [Fact]
        public void Tab_group_tabs_are_sanitized_too()
        {
            var g = new TabGroupData { Tabs = { new FenceData { Width = -1 } } };
            LayoutValidator.SanitizeGroups(new List<TabGroupData> { g });
            Assert.Equal(280, g.Tabs[0].Width);
        }

        [Fact]
        public void Default_settings_need_no_repairs()
        {
            Assert.Equal(0, LayoutValidator.SanitizeSettings(new AppSettings()));
        }

        [Fact]
        public void Settings_out_of_range_values_are_clamped()
        {
            var s = new AppSettings { AutoSaveInterval = -3, SnapTolerance = double.NaN, GridColumns = 0, GridRows = 999 };
            LayoutValidator.SanitizeSettings(s);

            Assert.Equal(new AppSettings().AutoSaveInterval, s.AutoSaveInterval);
            Assert.Equal(new AppSettings().SnapTolerance, s.SnapTolerance);
            Assert.Equal(1, s.GridColumns);
            Assert.Equal(64, s.GridRows);
        }

        [Fact]
        public void A_future_update_check_date_is_reset_so_updates_are_not_blocked()
        {
            var s = new AppSettings { LastUpdateCheckUtc = DateTime.UtcNow.AddYears(5) };
            LayoutValidator.SanitizeSettings(s);
            Assert.Equal(DateTime.MinValue, s.LastUpdateCheckUtc);
        }

        [Fact]
        public void Duplicate_organizing_rules_are_removed()
        {
            var s = new AppSettings();
            int n = s.OrganizingRules.Count;
            s.OrganizingRules.AddRange(new AppSettings().OrganizingRules);

            LayoutValidator.SanitizeSettings(s);

            Assert.Equal(n, s.OrganizingRules.Count);
        }

        [Fact]
        public void A_valid_anchor_is_kept_and_an_invalid_one_is_dropped()
        {
            var good = new FenceData { Placement = new PlacementAnchor { MonitorDevice = "DISPLAY1", MonitorWidth = 1920, MonitorHeight = 1080, RelX = 0.5, RelY = 0.5 } };
            var nan  = new FenceData { Placement = new PlacementAnchor { MonitorWidth = 1920, MonitorHeight = 1080, RelX = double.NaN } };
            var zero = new FenceData { Placement = new PlacementAnchor { MonitorWidth = 0, MonitorHeight = 0 } };
            var far  = new FenceData { Placement = new PlacementAnchor { MonitorWidth = 1920, MonitorHeight = 1080, RelX = 50 } };

            Assert.Equal(0, LayoutValidator.SanitizeFence(good));
            Assert.NotNull(good.Placement);

            foreach (var bad in new[] { nan, zero, far })
            {
                Assert.Equal(1, LayoutValidator.SanitizeFence(bad));
                Assert.Null(bad.Placement);
            }
        }

        [Fact]
        public void An_invalid_tab_group_anchor_is_dropped()
        {
            var g = new TabGroupData { Placement = new PlacementAnchor { MonitorWidth = 5, MonitorHeight = 5 } };
            LayoutValidator.SanitizeGroups(new List<TabGroupData> { g });
            Assert.Null(g.Placement);
        }
    }
}
