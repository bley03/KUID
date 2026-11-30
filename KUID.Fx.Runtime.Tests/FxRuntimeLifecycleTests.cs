using System;
using System.Collections.Generic;
using System.Threading;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using Xunit;

namespace KUID.Fx.Runtime.Tests
{
    public class FxRuntimeLifecycleTests
    {
        [Fact]
        public void Create_assigns_stable_id_and_uses_a_sanitized_recipe_copy()
        {
            FxRecipe? factoryRecipe = null;
            using var runtime = new FxRuntime((recipe, seed) =>
            {
                factoryRecipe = recipe;
                return new FxSimulation(recipe, seed);
            });
            FxRecipe source = Recipe("copy");
            source.Layers[0].Max = 999;
            source.Layers[0].Rate = double.PositiveInfinity;
            source.Layers[0].Colors[0] = "not-a-color";

            FxInstanceId id = runtime.CreateInstance(source, seed: 7);

            Assert.NotEqual(Guid.Empty, id.Value);
            Assert.True(runtime.TryGetSnapshot(id, out FxInstanceSnapshot? first));
            Assert.True(runtime.TryGetSnapshot(id, out FxInstanceSnapshot? second));
            Assert.Equal(id, first!.Id);
            Assert.Equal(id, second!.Id);
            Assert.Equal(FxInstanceState.Created, first.State);
            Assert.NotSame(source, factoryRecipe);
            Assert.Equal(FxRecipe.MaxPerLayer, factoryRecipe!.Layers[0].Max);
            Assert.Equal(12, factoryRecipe.Layers[0].Rate);
            Assert.Empty(factoryRecipe.Layers[0].Colors);
            Assert.Equal(999, source.Layers[0].Max);
            Assert.Equal(double.PositiveInfinity, source.Layers[0].Rate);
            Assert.Equal("not-a-color", source.Layers[0].Colors[0]);
        }

        [Fact]
        public void Pause_reasons_accumulate_and_resume_independently()
        {
            using var runtime = new FxRuntime();
            FxInstanceId id = runtime.CreateInstance(Recipe("pause"), seed: 1);

            Assert.True(runtime.Start(id));
            Assert.True(runtime.Pause(id, FxPauseReason.OwnerHidden));
            Assert.True(runtime.Pause(id, FxPauseReason.Inactivity));
            AssertSnapshot(runtime, id, FxInstanceState.Paused,
                FxPauseReason.OwnerHidden | FxPauseReason.Inactivity);

            Assert.True(runtime.Resume(id, FxPauseReason.OwnerHidden));
            AssertSnapshot(runtime, id, FxInstanceState.Paused, FxPauseReason.Inactivity);
            Assert.True(runtime.Resume(id, FxPauseReason.Inactivity));
            AssertSnapshot(runtime, id, FxInstanceState.Running, FxPauseReason.None);

            Assert.False(runtime.Resume(id, FxPauseReason.Inactivity));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => runtime.Pause(id, FxPauseReason.Inactivity | FxPauseReason.OwnerHidden));
        }

        [Fact]
        public void Destroy_is_idempotent_and_releases_instance_subscriptions()
        {
            using var runtime = new FxRuntime();
            FxInstanceId id = runtime.CreateInstance(Recipe("destroy"), seed: 2);
            var received = new List<FxInstanceSnapshot>();
            IDisposable subscription = runtime.Subscribe(id, received.Add);

            Assert.True(runtime.Start(id));
            Assert.True(runtime.DestroyInstance(id));
            Assert.True(subscription is FxSubscription token && token.IsDisposed);
            Assert.Equal(FxInstanceState.Running, received[0].State);
            Assert.Equal(FxInstanceState.Disposed, received[1].State);
            Assert.False(runtime.DestroyInstance(id));
            Assert.False(runtime.TryGetSnapshot(id, out _));

            FxInstanceId otherId = runtime.CreateInstance(Recipe("other"), seed: 3);
            Assert.True(runtime.Start(otherId));
            Assert.Equal(2, received.Count);
        }

        [Fact]
        public void Construction_failure_is_isolated_to_its_instance()
        {
            using var runtime = new FxRuntime((recipe, seed) =>
            {
                if (recipe.Id == "broken") throw new InvalidOperationException("simulación no disponible");
                return new FxSimulation(recipe, seed);
            });

            FxInstanceId healthyId = runtime.CreateInstance(Recipe("healthy"), seed: 5);
            Assert.True(runtime.Start(healthyId));
            FxInstanceId brokenId = runtime.CreateInstance(Recipe("broken"), seed: 4);

            AssertSnapshot(runtime, brokenId, FxInstanceState.Faulted, FxPauseReason.None);
            Assert.True(runtime.TryGetSnapshot(brokenId, out FxInstanceSnapshot? broken));
            Assert.Equal("simulación no disponible", broken!.ErrorMessage);
            AssertSnapshot(runtime, healthyId, FxInstanceState.Running, FxPauseReason.None);
            Assert.False(runtime.Start(brokenId));
        }

        [Fact]
        public void Throwing_observer_does_not_block_other_observers_or_instance_state()
        {
            using var runtime = new FxRuntime();
            FxInstanceId id = runtime.CreateInstance(Recipe("observers"), seed: 6);
            int goodObserverCalls = 0;
            using IDisposable bad = runtime.Subscribe(id, _ => throw new InvalidOperationException("observer failed"));
            using IDisposable good = runtime.Subscribe(id, _ => goodObserverCalls++);

            Assert.True(runtime.Start(id));

            Assert.Equal(1, goodObserverCalls);
            AssertSnapshot(runtime, id, FxInstanceState.Running, FxPauseReason.None);
        }

        [Fact]
        public void Dispose_releases_all_instances_and_rejects_new_work()
        {
            var runtime = new FxRuntime();
            FxInstanceId first = runtime.CreateInstance(Recipe("first"), seed: 7);
            FxInstanceId second = runtime.CreateInstance(Recipe("second"), seed: 8);
            var observed = new List<FxInstanceSnapshot>();
            IDisposable firstSubscription = runtime.Subscribe(first, observed.Add);
            IDisposable secondSubscription = runtime.Subscribe(second, observed.Add);

            runtime.Dispose();
            runtime.Dispose();

            Assert.True(firstSubscription is FxSubscription firstToken && firstToken.IsDisposed);
            Assert.True(secondSubscription is FxSubscription secondToken && secondToken.IsDisposed);
            Assert.Equal(2, observed.Count);
            Assert.All(observed, snapshot => Assert.Equal(FxInstanceState.Disposed, snapshot.State));
            Assert.Throws<ObjectDisposedException>(() => runtime.CreateInstance(Recipe("late")));
        }

        [Fact]
        public void Lifecycle_operations_require_the_owner_thread()
        {
            using var runtime = new FxRuntime();
            FxInstanceId id = runtime.CreateInstance(Recipe("thread"), seed: 9);
            Exception? error = null;
            var worker = new Thread(() =>
            {
                try { runtime.Start(id); }
                catch (Exception ex) { error = ex; }
            });

            worker.Start();
            worker.Join();

            Assert.IsType<InvalidOperationException>(error);
            AssertSnapshot(runtime, id, FxInstanceState.Created, FxPauseReason.None);
        }

        private static FxRecipe Recipe(string id) => new()
        {
            Id = id,
            Layers = { new FxLayer { Max = 4, Rate = 1, Colors = { "#FFFFFF" } } }
        };

        private static void AssertSnapshot(FxRuntime runtime, FxInstanceId id,
            FxInstanceState state, FxPauseReason reasons)
        {
            Assert.True(runtime.TryGetSnapshot(id, out FxInstanceSnapshot? snapshot));
            Assert.Equal(state, snapshot!.State);
            Assert.Equal(reasons, snapshot.PauseReasons);
        }
    }
}
