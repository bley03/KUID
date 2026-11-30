using System;
using KUID.Services.Fx;
using Xunit;

namespace KUID.Tests
{
    public class FxValueRulesTests
    {
        [Fact]
        public void Speed_clamp_preserves_historical_bounds_and_fallback()
        {
            AssertCases(new[]
            {
                (double.NaN, 1.0), (double.PositiveInfinity, 1.0), (double.NegativeInfinity, 1.0),
                (-5.0, 0.1), (0.1, 0.1), (0.75, 0.75), (4.0, 4.0), (5.0, 4.0)
            }, FxValueRules.ClampSpeed);
        }

        [Fact]
        public void Density_clamp_preserves_historical_bounds_and_fallback()
        {
            AssertCases(new[]
            {
                (double.NaN, 1.0), (double.PositiveInfinity, 1.0), (double.NegativeInfinity, 1.0),
                (-5.0, 0.0), (0.0, 0.0), (0.75, 0.75), (3.0, 3.0), (5.0, 3.0)
            }, FxValueRules.ClampDensity);
        }

        [Fact]
        public void Brightness_clamp_preserves_historical_bounds_and_fallback()
        {
            AssertCases(new[]
            {
                (double.NaN, 1.0), (double.PositiveInfinity, 1.0), (double.NegativeInfinity, 1.0),
                (-5.0, 0.2), (0.2, 0.2), (0.75, 0.75), (2.0, 2.0), (5.0, 2.0)
            }, FxValueRules.ClampBrightness);
        }

        [Fact]
        public void Size_clamp_preserves_historical_bounds_and_fallback()
        {
            AssertCases(new[]
            {
                (double.NaN, 1.0), (double.PositiveInfinity, 1.0), (double.NegativeInfinity, 1.0),
                (-5.0, 0.5), (0.5, 0.5), (0.75, 0.75), (2.5, 2.5), (5.0, 2.5)
            }, FxValueRules.ClampSize);
        }

        [Fact]
        public void Wind_clamp_preserves_historical_bounds_and_fallback()
        {
            AssertCases(new[]
            {
                (double.NaN, 0.0), (double.PositiveInfinity, 0.0), (double.NegativeInfinity, 0.0),
                (-5.0, -1.0), (-1.0, -1.0), (0.75, 0.75), (1.0, 1.0), (5.0, 1.0)
            }, FxValueRules.ClampWind);
        }

        [Fact]
        public void Color_normalization_preserves_historical_rgb_rules()
        {
            Assert.Equal(string.Empty, FxValueRules.NormalizeColor(null));
            Assert.Equal(string.Empty, FxValueRules.NormalizeColor("  "));
            Assert.Equal("#AABBCC", FxValueRules.NormalizeColor("#abc"));
            Assert.Equal("#FF0088", FxValueRules.NormalizeColor(" f08 "));
            Assert.Equal("#ABCDEF", FxValueRules.NormalizeColor("ABCDEF"));
            Assert.Equal(string.Empty, FxValueRules.NormalizeColor("#12GG00"));
            Assert.Equal(string.Empty, FxValueRules.NormalizeColor("#1234"));
        }

        [Fact]
        public void Color_list_normalization_preserves_historical_filter_and_limit()
        {
            Assert.Equal("#FF00FF,#FFFF00", FxValueRules.NormalizeColorList("f0f,invalid;ff0"));
            Assert.Equal("#FFFFFF,#0000FF,#FF0000,#00FF00,#0000FF",
                FxValueRules.NormalizeColorList("fff #0000ff f00 0f0 00f fff000"));
            Assert.Equal(string.Empty, FxValueRules.NormalizeColorList("invalid,also-invalid"));
        }

        private static void AssertCases((double Input, double Expected)[] cases, Func<double, double> clamp)
        {
            foreach (var testCase in cases)
                Assert.Equal(testCase.Expected, clamp(testCase.Input));
        }
    }
}
