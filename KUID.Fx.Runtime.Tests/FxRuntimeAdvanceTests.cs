using System;
using System.Threading;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using Xunit;

namespace KUID.Fx.Runtime.Tests
{
    public class FxRuntimeAdvanceTests
    {
        [Fact]
        public void Advance_steps_only_running_instances_and_respects_accumulated_pauses()
        {
            var simulations = new System.Collections.Generic.Dictionary<string, FxSimulation>();
            using var runtime = new FxRuntime((recipe, seed) => CreateSizedSimulation(recipe, seed, simulations));
            FxInstanceId running = runtime.CreateInstance(Recipe("running"), 1);
            FxInstanceId paused = runtime.CreateInstance(Recipe("paused"), 2);
            FxInstanceId created = runtime.CreateInstance(Recipe("created"), 3);
            Assert.True(runtime.Start(running));
            Assert.True(runtime.Start(paused));
            Assert.True(runtime.Pause(paused, FxPauseReason.OwnerHidden));
            Assert.True(runtime.Pause(paused, FxPauseReason.Inactivity));

            Assert.True(runtime.Advance(0.05));

            Assert.Equal(0.05, simulations["running"].Time, 10);
            Assert.Equal(0, simulations["paused"].Time);
            Assert.Equal(0, simulations["created"].Time);
            Assert.True(runtime.Resume(paused, FxPauseReason.OwnerHidden));
            Assert.True(runtime.Advance(0.05));
            Assert.Equal(0, simulations["paused"].Time);
            Assert.True(runtime.Resume(paused, FxPauseReason.Inactivity));
            Assert.True(runtime.Advance(0.05));
            Assert.Equal(0.05, simulations["paused"].Time, 10);
        }

        [Fact]
        public void Advance_ignores_invalid_deltas_and_caps_long_deltas()
        {
            var appliedDeltas = new System.Collections.Generic.List<double>();
            var simulations = new System.Collections.Generic.Dictionary<string, FxSimulation>();
            using var runtime = new FxRuntime(
                (recipe, seed) => CreateSizedSimulation(recipe, seed, simulations),
                (simulation, dt) =>
                {
                    appliedDeltas.Add(dt);
                    simulation.Step(dt);
                });
            FxInstanceId id = runtime.CreateInstance(Recipe("dt"), 4);
            Assert.True(runtime.Start(id));

            Assert.False(runtime.Advance(double.NaN));
            Assert.False(runtime.Advance(double.PositiveInfinity));
            Assert.False(runtime.Advance(-0.01));
            Assert.False(runtime.Advance(0));
            Assert.Empty(appliedDeltas);

            Assert.True(runtime.Advance(0.04));
            Assert.True(runtime.Advance(10));

            Assert.Equal(new[] { 0.04, FxRuntime.MaxDeltaSeconds }, appliedDeltas);
            Assert.Equal(0.14, simulations["dt"].Time, 10);
        }

        [Fact]
        public void Advance_skips_destroyed_instances()
        {
            var simulations = new System.Collections.Generic.Dictionary<string, FxSimulation>();
            using var runtime = new FxRuntime((recipe, seed) => CreateSizedSimulation(recipe, seed, simulations));
            FxInstanceId id = runtime.CreateInstance(Recipe("destroyed"), 8);
            Assert.True(runtime.Start(id));
            Assert.True(runtime.DestroyInstance(id));
            Assert.False(runtime.DestroyInstance(id));

            Assert.True(runtime.Advance(0.05));

            Assert.Equal(0, simulations["destroyed"].Time);
            Assert.False(runtime.TryGetSnapshot(id, out _));
        }

        [Fact]
        public void Fault_in_one_instance_does_not_interrupt_the_rest_or_retry_the_faulted_instance()
        {
            int failingCalls = 0;
            var simulations = new System.Collections.Generic.Dictionary<string, FxSimulation>();
            using var runtime = new FxRuntime(
                (recipe, seed) => CreateSizedSimulation(recipe, seed, simulations),
                (simulation, dt) =>
                {
                    if (simulation.Recipe.Id == "broken")
                    {
                        failingCalls++;
                        throw new InvalidOperationException("step failed");
                    }
                    simulation.Step(dt);
                });
            FxInstanceId broken = runtime.CreateInstance(Recipe("broken"), 5);
            FxInstanceId healthy = runtime.CreateInstance(Recipe("healthy"), 6);
            Assert.True(runtime.Start(broken));
            Assert.True(runtime.Start(healthy));

            Assert.True(runtime.Advance(0.05));
            Assert.True(runtime.TryGetSnapshot(broken, out FxInstanceSnapshot? brokenSnapshot));
            Assert.Equal(FxInstanceState.Faulted, brokenSnapshot!.State);
            Assert.Equal("step failed", brokenSnapshot.ErrorMessage);
            Assert.Equal(0.05, simulations["healthy"].Time, 10);

            Assert.True(runtime.Advance(0.05));
            Assert.Equal(1, failingCalls);
            Assert.Equal(0.10, simulations["healthy"].Time, 10);
        }

        [Fact]
        public void Reentrant_advance_is_ignored_and_does_not_step_twice()
        {
            FxRuntime? runtime = null;
            int nestedResult = -1;
            var simulations = new System.Collections.Generic.Dictionary<string, FxSimulation>();
            runtime = new FxRuntime(
                (recipe, seed) => CreateSizedSimulation(recipe, seed, simulations),
                (simulation, dt) =>
                {
                    nestedResult = runtime!.Advance(dt) ? 1 : 0;
                    simulation.Step(dt);
                });
            using (runtime)
            {
                FxInstanceId id = runtime.CreateInstance(Recipe("reentrant"), 7);
                Assert.True(runtime.Start(id));

                Assert.True(runtime.Advance(0.05));

                Assert.Equal(0, nestedResult);
                Assert.Equal(0.05, simulations["reentrant"].Time, 10);
            }
        }

        [Fact]
        public void Advance_requires_the_owner_thread()
        {
            using var runtime = new FxRuntime();
            Exception? error = null;
            var worker = new Thread(() =>
            {
                try { runtime.Advance(0.016); }
                catch (Exception ex) { error = ex; }
            });

            worker.Start();
            worker.Join();

            Assert.IsType<InvalidOperationException>(error);
        }

        private static FxSimulation CreateSizedSimulation(FxRecipe recipe, int? seed,
            System.Collections.Generic.IDictionary<string, FxSimulation> simulations)
        {
            var simulation = new FxSimulation(recipe, seed);
            simulation.Resize(100, 100);
            simulations[recipe.Id] = simulation;
            return simulation;
        }

        private static FxRecipe Recipe(string id) => new()
        {
            Id = id,
            Warmup = 0,
            Layers = { new FxLayer { Max = 4, Rate = 0, Colors = { "#FFFFFF" } } }
        };
    }
}
