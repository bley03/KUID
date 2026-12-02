using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using Xunit;

namespace KUID.Tests
{
    /// <summary>
    /// Perfiles de rendimiento v2: Ahorro aligera los efectos (30 fps, menos partículas) y Gaming los retira sin dejarlos
    /// congelados; en ambos el borde animado sigue disponible (no depende de AmbientFx).
    /// </summary>
    public class PerformanceProfilesV2Tests
    {
        [Fact]
        public void Balanced_keeps_everything_untouched()
        {
            PerformancePlan plan = PerformancePolicy.PlanFor(PerformanceProfile.Balanced);
            Assert.True(plan.AmbientFx);
            Assert.Equal(1.0, plan.ParticleDensity);
            Assert.Equal(0, plan.FpsCap);
        }

        [Fact]
        public void PowerSaver_keeps_effects_alive_but_light()
        {
            PerformancePlan plan = PerformancePolicy.PlanFor(PerformanceProfile.PowerSaver);
            Assert.True(plan.AmbientFx);                       // ya no se congelan ni se apagan
            Assert.InRange(plan.ParticleDensity, 0.1, 0.8);    // menos partículas
            Assert.Equal(30, plan.FpsCap);
            Assert.False(plan.Animations);                     // transiciones de panel y de iconos siguen fuera
            Assert.False(plan.VisualEffects);
        }

        [Fact]
        public void Gaming_removes_ambient_particles_instead_of_freezing_them()
        {
            PerformancePlan plan = PerformancePolicy.PlanFor(PerformanceProfile.Gaming);
            Assert.False(plan.AmbientFx);
            Assert.Equal(0.0, plan.ParticleDensity);
            Assert.Equal(30, plan.FpsCap);
        }

        [Fact]
        public void Lowering_the_density_of_a_running_effect_removes_particles_and_raising_it_brings_them_back()
        {
            Assert.True(FxLibrary.TryGetBuiltin("nieve_azul", out FxRecipe recipe));
            var sim = new FxSimulation(recipe, 4);
            sim.Resize(320, 220);
            for (int i = 0; i < 600; i++) sim.Step(1 / 60.0);
            int full = sim.Count;
            Assert.True(full > 10);

            sim.Density = PerformancePlan.PowerSaver.ParticleDensity;
            Assert.True(sim.Count < full);                     // las sobrantes se retiran de golpe

            for (int i = 0; i < 600; i++) sim.Step(1 / 60.0);
            Assert.True(sim.Count < full);                     // y se mantiene ligero mientras dura el perfil

            sim.Density = 1.0;
            for (int i = 0; i < 900; i++) sim.Step(1 / 60.0);
            Assert.True(sim.Count > PerformancePlan.PowerSaver.ParticleDensity * full);   // al volver a Equilibrado se recupera
        }
    }
}
