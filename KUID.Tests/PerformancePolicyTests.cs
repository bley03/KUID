using KUID.Models;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class PerformancePolicyTests
    {
        [Fact]
        public void Balanced_with_auto_goes_to_Gaming_only_while_a_game_is_active()
        {
            Assert.Equal(PerformanceProfile.Gaming,   PerformancePolicy.Resolve(PerformanceProfile.Balanced, true,  true));
            Assert.Equal(PerformanceProfile.Balanced, PerformancePolicy.Resolve(PerformanceProfile.Balanced, true,  false));
            Assert.Equal(PerformanceProfile.Balanced, PerformancePolicy.Resolve(PerformanceProfile.Balanced, false, true));
        }

        [Fact]
        public void Explicit_profiles_are_never_overridden_by_game_detection()
        {
            Assert.Equal(PerformanceProfile.Gaming,     PerformancePolicy.Resolve(PerformanceProfile.Gaming,     true, false));
            Assert.Equal(PerformanceProfile.PowerSaver, PerformancePolicy.Resolve(PerformanceProfile.PowerSaver, true, true));
        }

        [Fact]
        public void Unknown_profile_value_falls_back_to_Balanced()
        {
            var bogus = (PerformanceProfile)99;
            Assert.Equal(PerformanceProfile.Balanced, PerformancePolicy.Sanitize(bogus));
            Assert.Equal(PerformancePlan.Balanced, PerformancePolicy.PlanFor(bogus));
        }

        [Fact]
        public void Balanced_plan_keeps_everything_on()
        {
            var p = PerformancePlan.Balanced;
            Assert.True(p.Animations && p.VisualEffects && p.TrayNotifications
                        && p.LiveDesktopWatching && p.LivePortalRefresh && p.UpdateChecks);
        }

        [Fact]
        public void Gaming_plan_turns_off_every_optional_activity()
        {
            var p = PerformancePolicy.PlanFor(PerformanceProfile.Gaming);
            Assert.False(p.Animations);
            Assert.False(p.VisualEffects);
            Assert.False(p.TrayNotifications);
            Assert.False(p.LiveDesktopWatching);
            Assert.False(p.LivePortalRefresh);
            Assert.False(p.UpdateChecks);
        }

        [Fact]
        public void PowerSaver_plan_cuts_cost_but_keeps_functionality()
        {
            var p = PerformancePolicy.PlanFor(PerformanceProfile.PowerSaver);
            Assert.False(p.Animations);
            Assert.False(p.VisualEffects);
            Assert.False(p.UpdateChecks);
            Assert.True(p.LiveDesktopWatching);   // sigue organizando
            Assert.True(p.LivePortalRefresh);     // los portales siguen al día
            Assert.True(p.TrayNotifications);
        }

        [Theory]
        [InlineData(PerformanceProfile.Balanced,   true,  true)]
        [InlineData(PerformanceProfile.Balanced,   false, false)]
        [InlineData(PerformanceProfile.Gaming,     true,  false)]
        [InlineData(PerformanceProfile.PowerSaver, true,  false)]
        public void Detection_polling_is_only_needed_in_Balanced_with_auto(PerformanceProfile p, bool auto, bool expected)
        {
            Assert.Equal(expected, PerformancePolicy.NeedsGameDetection(p, auto));
        }
    }
}
