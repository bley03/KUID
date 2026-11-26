using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class ParticleFieldTests
    {
        private static ParticleField Make(ParticleKind kind, double w = 300, double h = 400, int seed = 7)
        {
            var f = new ParticleField(kind, seed);
            f.Resize(w, h);
            return f;
        }

        [Fact]
        public void Density_zero_or_tiny_panel_creates_no_particles()
        {
            var f = Make(ParticleKind.Rain);
            Assert.True(f.Count > 0);
            f.Density = 0;
            Assert.Equal(0, f.Count);

            Assert.Equal(0, Make(ParticleKind.Snow, 4, 4).Count);
        }

        [Fact]
        public void Count_scales_with_area_and_density_and_is_capped()
        {
            int small = Make(ParticleKind.Rain, 200, 200).Count;
            int big   = Make(ParticleKind.Rain, 400, 400).Count;
            Assert.True(big > small);

            var f = Make(ParticleKind.Rain, 400, 400);
            int before = f.Count;
            f.Density = 2;
            Assert.True(f.Count > before);

            var huge = Make(ParticleKind.Starfield, 5000, 5000);
            huge.Density = 3;
            Assert.Equal(ParticleField.MaxParticles, huge.Count);
        }

        [Fact]
        public void Aurora_uses_a_handful_of_big_blobs_regardless_of_panel_size()
        {
            Assert.InRange(Make(ParticleKind.Aurora, 300, 400).Count, 2, 6);
            Assert.InRange(Make(ParticleKind.Aurora, 2000, 2000).Count, 2, 6);
        }

        [Fact]
        public void Resizing_keeps_existing_particles()
        {
            var f = Make(ParticleKind.Snow, 300, 400);
            double x0 = f.Particles[0].X;
            f.Resize(310, 410);
            Assert.Equal(x0, f.Particles[0].X);
        }

        [Fact]
        public void Same_seed_gives_the_same_simulation()
        {
            var a = Make(ParticleKind.Embers);
            var b = Make(ParticleKind.Embers);
            for (int i = 0; i < 50; i++) { a.Step(0.033); b.Step(0.033); }
            Assert.Equal(a.Count, b.Count);
            Assert.Equal(a.Particles[0].X, b.Particles[0].X);
            Assert.Equal(a.Particles[0].Y, b.Particles[0].Y);
        }

        [Fact]
        public void Speed_scales_the_movement()
        {
            var slow = Make(ParticleKind.Rain); slow.Speed = 1;
            var fast = Make(ParticleKind.Rain); fast.Speed = 2;
            double y1 = slow.Particles[0].Y, y2 = fast.Particles[0].Y;
            slow.Step(0.01); fast.Step(0.01);
            double d1 = slow.Particles[0].Y - y1, d2 = fast.Particles[0].Y - y2;
            Assert.True(d1 > 0);
            Assert.True(System.Math.Abs(d2 - 2 * d1) < 1e-9);
        }

        [Theory]
        [InlineData(ParticleKind.Rain)]
        [InlineData(ParticleKind.Snow)]
        [InlineData(ParticleKind.Embers)]
        [InlineData(ParticleKind.Starfield)]
        [InlineData(ParticleKind.Aurora)]
        [InlineData(ParticleKind.Fireflies)]
        [InlineData(ParticleKind.Bubbles)]
        [InlineData(ParticleKind.Meteors)]
        [InlineData(ParticleKind.Petals)]
        [InlineData(ParticleKind.Bokeh)]
        [InlineData(ParticleKind.Fog)]
        public void Particles_stay_finite_and_near_the_panel_over_a_long_run(ParticleKind kind)
        {
            var f = Make(kind);
            f.Speed = 3;
            for (int i = 0; i < 2000; i++) f.Step(0.033);

            foreach (var p in f.Particles)
            {
                Assert.False(double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.X) || double.IsInfinity(p.Y));
                Assert.True(p.X > -400 && p.X < f.Width + 400, $"{kind} X fuera de rango: {p.X}");
                Assert.True(p.Y > -200 && p.Y < f.Height + 200, $"{kind} Y fuera de rango: {p.Y}");
                Assert.True(p.Alpha >= 0 && p.Alpha <= 1, $"{kind} alpha fuera de rango: {p.Alpha}");
            }
        }

        [Fact]
        public void Long_pause_does_not_teleport_particles()
        {
            var f = Make(ParticleKind.Snow);
            double y = f.Particles[0].Y;
            f.Step(60);                       // 60 s de pausa → se trata como 0.1 s
            Assert.True(System.Math.Abs(f.Particles[0].Y - y) < 20);
            f.Step(double.NaN);               // no debe romper nada
        }

        // ── Catálogo y personalización ──────────────────────────────────────
        [Theory]
        [InlineData("fx-rain", true)]
        [InlineData("FX-Snow", true)]
        [InlineData("fx-embers", true)]
        [InlineData("fx-starfield", true)]
        [InlineData("fx-aurora", true)]
        [InlineData("fx-stars", true)]
        [InlineData("fx-fireflies", true)]
        [InlineData("fx-bubbles", true)]
        [InlineData("fx-meteors", true)]
        [InlineData("fx-petals", true)]
        [InlineData("fx-bokeh", true)]
        [InlineData("fx-fog", true)]
        [InlineData("pulse", false)]
        [InlineData("rain", false)]      // el tema antiguo «rain» (solo brillo) no es de partículas
        [InlineData("fx-nope", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void TryGetKind_only_accepts_fx_themes(string? id, bool expected)
        {
            Assert.Equal(expected, AnimationThemes.TryGetKind(id, out _));
        }

        [Theory]
        [InlineData("rain", true)]
        [InlineData("Embers", true)]
        [InlineData("fx-snow", true)]
        [InlineData("glow", false)]
        public void Mod_type_names_are_parsed(string name, bool expected)
        {
            Assert.Equal(expected, AnimationThemes.TryParseTypeName(name, out _));
        }

        [Theory]
        [InlineData("#ff8800", "#FF8800")]
        [InlineData("ff8800", "#FF8800")]
        [InlineData("f80", "#FF8800")]
        [InlineData(" #AbC ", "#AABBCC")]
        [InlineData("#GG0000", "")]
        [InlineData("#12345", "")]
        [InlineData("#80FF8800", "")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void NormalizeColor_accepts_valid_hex_and_rejects_the_rest(string? input, string expected)
        {
            Assert.Equal(expected, AnimationThemes.NormalizeColor(input));
        }

        [Fact]
        public void Speed_and_density_are_clamped_and_nan_becomes_default()
        {
            Assert.Equal(AnimationThemes.MaxSpeed, AnimationThemes.ClampSpeed(99));
            Assert.Equal(AnimationThemes.MinSpeed, AnimationThemes.ClampSpeed(-5));
            Assert.Equal(1.0, AnimationThemes.ClampSpeed(double.NaN));
            Assert.Equal(AnimationThemes.MaxDensity, AnimationThemes.ClampDensity(50));
            Assert.Equal(0.0, AnimationThemes.ClampDensity(-1));
            Assert.Equal(1.0, AnimationThemes.ClampDensity(double.PositiveInfinity));
        }
    }
}
