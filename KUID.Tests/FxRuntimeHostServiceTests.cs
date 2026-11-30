using System;
using System.Runtime.InteropServices;
using KUID.Services;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using Xunit;

namespace KUID.Tests
{
    public class FxRuntimeHostServiceTests
    {
        [Fact]
        public void Host_creates_and_manages_instances_and_hooks_only_running_work()
        {
            using var host = new FxRuntimeHostService();
            host.Start();

            FxInstanceId first = host.CreateInstance(Recipe("first"), seed: 10);
            FxInstanceId second = host.CreateInstance(Recipe("second"), seed: 11);
            Assert.NotEqual(first, second);
            Assert.Equal(2, host.InstanceCount);
            AssertSnapshot(host, first, FxInstanceState.Created, FxPauseReason.None);

            Assert.True(host.StartInstance(first));
            Assert.True(host.StartInstance(second));
            AssertSnapshot(host, second, FxInstanceState.Running, FxPauseReason.None);
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(1))); // establish frame baseline
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(1.05)));
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(1.05))); // duplicate WPF render timestamp

            Assert.True(host.PauseInstance(first, FxPauseReason.OwnerHidden));
            Assert.True(host.PauseInstance(first, FxPauseReason.Inactivity));
            AssertSnapshot(host, second, FxInstanceState.Running, FxPauseReason.None);
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(1.10))); // second instance continues independently
            Assert.True(host.ResumeInstance(first, FxPauseReason.OwnerHidden));
            AssertSnapshot(host, first, FxInstanceState.Paused, FxPauseReason.Inactivity);
            Assert.True(host.ResumeInstance(first, FxPauseReason.Inactivity));
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(2))); // running second instance keeps the shared host active
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(2.05)));

            Assert.True(host.DestroyInstance(first));
            Assert.False(host.DestroyInstance(first));
            Assert.Equal(1, host.InstanceCount);
            Assert.True(host.TryGetSnapshot(second, out FxInstanceSnapshot? secondSnapshot));
            Assert.Equal(FxInstanceState.Running, secondSnapshot!.State);
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(2.10)));

            Assert.True(host.DestroyInstance(second));
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(2.15)));
        }

        [Fact]
        public void Host_recovers_from_recipe_creation_error_without_leaking_an_instance()
        {
            using var host = new FxRuntimeHostService();
            host.Start();

            Assert.ThrowsAny<ArgumentException>(() => host.CreateInstance(null!));
            Assert.Equal(0, host.InstanceCount);

            FxInstanceId id = host.CreateInstance(Recipe("after-error"), seed: 12);
            Assert.Equal(1, host.InstanceCount);
            Assert.True(host.StartInstance(id));
        }

        [Fact]
        public void Host_forwards_surface_dimensions_and_renderer_neutral_frames()
        {
            using var host = new FxRuntimeHostService();
            host.Start();
            FxRecipe recipe = Recipe("host-frame");
            FxInstanceId id = host.CreateInstance(recipe, seed: 14);

            Assert.True(host.ResizeInstance(id, new FxSurfaceSize(800, 450)));
            Assert.True(host.StartInstance(id));
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(3)));
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(3.1)));
            Assert.True(host.TryGetRenderFrame(id, out FxRenderFrame? frame));

            Assert.Equal(800, frame!.SurfaceSize.Width);
            Assert.Equal(450, frame.SurfaceSize.Height);
            Assert.Equal("host-frame", frame.RecipeId);
            Assert.NotEmpty(frame.Layers.Span[0].Particles.ToArray());
        }

        [Fact]
        public void Host_limits_update_frequency_and_accumulates_render_time_until_due()
        {
            using var host = new FxRuntimeHostService(targetFramesPerSecond: 20);
            host.Start();
            FxInstanceId id = host.CreateInstance(Recipe("cadence"), seed: 15);
            Assert.True(host.StartInstance(id));

            Assert.False(host.ProcessFrame(TimeSpan.Zero));
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(0.025)));
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(0.05)));
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(0.075)));
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(0.10)));
        }

        [Fact]
        public void Host_at_60fps_advances_on_every_60hz_frame_despite_timer_jitter()
        {
            using var host = new FxRuntimeHostService(targetFramesPerSecond: 60);
            host.Start();
            FxInstanceId id = host.CreateInstance(Recipe("jitter"), seed: 18);
            Assert.True(host.StartInstance(id));
            Assert.False(host.ProcessFrame(TimeSpan.Zero));
            double t = 0;
            for (int i = 0; i < 10; i++)
            {
                t += i % 2 == 0 ? 0.01662 : 0.01671;   // fotogramas de 60 Hz que no llegan exactamente a 1/60
                Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(t)), "fotograma " + i);
            }
        }

        [Fact]
        public void Host_at_30fps_is_steady_on_a_60hz_display()
        {
            using var host = new FxRuntimeHostService(targetFramesPerSecond: 30);
            host.Start();
            FxInstanceId id = host.CreateInstance(Recipe("steady"), seed: 19);
            Assert.True(host.StartInstance(id));
            Assert.False(host.ProcessFrame(TimeSpan.Zero));
            double t = 0;
            int advanced = 0;
            for (int frame = 1; frame <= 60; frame++)
            {
                t = frame * 0.016665;   // un segundo de pantalla a 60 Hz, con el error típico del reloj
                if (host.ProcessFrame(TimeSpan.FromSeconds(t))) advanced++;
            }
            Assert.InRange(advanced, 29, 31);   // antes: ~20-24 actualizaciones irregulares
        }

        [Fact]
        public void Target_fps_follows_the_user_fps_cap_and_can_change_live()
        {
            Assert.Equal(30, FxRuntimeHostService.TargetFpsForCap(30));
            Assert.Equal(FxRuntimeHostService.UncappedFramesPerSecond, FxRuntimeHostService.TargetFpsForCap(0));
            using var host = new FxRuntimeHostService(targetFramesPerSecond: 60);
            host.Start();
            FxInstanceId id = host.CreateInstance(Recipe("live-cap"), seed: 20);
            Assert.True(host.StartInstance(id));
            Assert.False(host.ProcessFrame(TimeSpan.Zero));
            host.SetTargetFramesPerSecond(10);
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(0.05)));   // con 10 FPS aún no toca
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(0.10)));
        }

        [Fact]
        public void Host_does_not_notify_renderer_after_all_instances_are_paused()
        {
            using var host = new FxRuntimeHostService();
            host.Start();
            FxInstanceId id = host.CreateInstance(Recipe("paused-frame"), seed: 16);
            int renderedUpdates = 0;
            host.FrameAdvanced += () => renderedUpdates++;
            Assert.True(host.StartInstance(id));
            Assert.False(host.ProcessFrame(TimeSpan.Zero));
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(0.05)));
            Assert.Equal(1, renderedUpdates);

            Assert.True(host.PauseInstance(id, FxPauseReason.Manual));
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(0.10)));
            Assert.Equal(1, renderedUpdates);
        }

        [Fact]
        public void Render_frame_packs_particle_trails_into_one_immutable_layer_buffer()
        {
            using var host = new FxRuntimeHostService(targetFramesPerSecond: 10);
            host.Start();
            FxRecipe recipe = new()
            {
                Id = "packed-trails",
                Warmup = 0,
                Layers =
                {
                    new FxLayer
                    {
                        Shape = FxShape.Dot, Region = FxRegion.Center,
                        Rate = 20, Max = 8, SpeedMin = 30, SpeedMax = 30,
                        Angle = 0, Spread = 0, LifeMin = 20, LifeMax = 20, Trail = 5
                    }
                }
            };
            FxInstanceId id = host.CreateInstance(recipe, seed: 17);
            Assert.True(host.ResizeInstance(id, new FxSurfaceSize(400, 300)));
            Assert.True(host.StartInstance(id));
            for (int i = 0; i < 10; i++)
                Assert.True(host.Advance(0.1));
            Assert.True(host.TryGetRenderFrame(id, out FxRenderFrame? frame));

            var trails = frame!.Layers.Span[0].Particles.Span;
            int nonEmptyTrails = 0;
            Array? sharedBuffer = null;
            for (int i = 0; i < trails.Length; i++)
            {
                if (trails[i].Trail.IsEmpty) continue;
                Assert.True(MemoryMarshal.TryGetArray(trails[i].Trail, out ArraySegment<FxRenderPoint> segment));
                if (sharedBuffer == null) sharedBuffer = segment.Array;
                else Assert.Same(sharedBuffer, segment.Array);
                nonEmptyTrails++;
            }

            Assert.True(nonEmptyTrails > 1);
        }

        [Fact]
        public void Host_disposal_is_idempotent_and_stops_all_future_advances()
        {
            var host = new FxRuntimeHostService();
            host.Start();
            FxInstanceId id = host.CreateInstance(Recipe("close"), seed: 13);
            Assert.True(host.StartInstance(id));
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(5)));
            Assert.True(host.ProcessFrame(TimeSpan.FromSeconds(5.05)));

            host.Stop();
            host.Stop();
            host.Dispose();

            Assert.True(host.IsDisposed);
            Assert.False(host.ProcessFrame(TimeSpan.FromSeconds(5.10)));
            Assert.Throws<ObjectDisposedException>(() => host.StartInstance(id));
        }

        private static FxRecipe Recipe(string id) => new()
        {
            Id = id,
            Warmup = 0,
            Layers = { new FxLayer { Rate = 30, Max = 2, Colors = { "#FFFFFF" } } }
        };

        private static void AssertSnapshot(FxRuntimeHostService host, FxInstanceId id,
            FxInstanceState expectedState, FxPauseReason expectedReasons)
        {
            Assert.True(host.TryGetSnapshot(id, out FxInstanceSnapshot? snapshot));
            Assert.Equal(expectedState, snapshot!.State);
            Assert.Equal(expectedReasons, snapshot.PauseReasons);
        }
    }
}
