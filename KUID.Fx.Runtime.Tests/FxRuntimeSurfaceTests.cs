using System;
using System.Linq;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using Xunit;

namespace KUID.Fx.Runtime.Tests
{
    public class FxRuntimeSurfaceTests
    {
        [Fact]
        public void Surface_size_initializes_and_updates_the_instance_bounds()
        {
            using var runtime = new FxRuntime();
            FxInstanceId id = runtime.CreateInstance(Recipe("surface"), seed: 20);

            Assert.True(runtime.TryGetRenderFrame(id, out FxRenderFrame? initial));
            Assert.False(initial!.SurfaceSize.IsValid);
            Assert.Equal(0, initial.SurfaceSize.Width);
            Assert.Equal(0, initial.SurfaceSize.Height);

            Assert.True(runtime.ResizeInstance(id, new FxSurfaceSize(320, 180)));
            Assert.True(runtime.TryGetRenderFrame(id, out FxRenderFrame? resized));
            Assert.True(resized!.SurfaceSize.IsValid);
            Assert.Equal(320, resized.SurfaceSize.Width);
            Assert.Equal(180, resized.SurfaceSize.Height);
        }

        [Theory]
        [InlineData(double.NaN, 100)]
        [InlineData(100, double.PositiveInfinity)]
        [InlineData(-1, 100)]
        [InlineData(100, 0)]
        [InlineData(0.5, 100)]
        public void Invalid_surface_size_clears_bounds_and_prevents_simulation(double width, double height)
        {
            using var runtime = new FxRuntime();
            FxInstanceId id = runtime.CreateInstance(Recipe("invalid"), seed: 21);
            Assert.True(runtime.ResizeInstance(id, new FxSurfaceSize(200, 100)));

            Assert.True(runtime.ResizeInstance(id, new FxSurfaceSize(width, height)));
            Assert.True(runtime.TryGetRenderFrame(id, out FxRenderFrame? invalid));
            Assert.False(invalid!.SurfaceSize.IsValid);
            Assert.Equal(0, invalid.SurfaceSize.Width);
            Assert.Equal(0, invalid.SurfaceSize.Height);

            Assert.True(runtime.Start(id));
            Assert.True(runtime.Advance(0.1));
            Assert.True(runtime.TryGetRenderFrame(id, out FxRenderFrame? afterStep));
            Assert.Equal(0, afterStep!.Time);
            Assert.Empty(afterStep.Layers.Span[0].Particles.ToArray());
        }

        [Fact]
        public void Simulation_frames_are_isolated_copies_with_prepared_visual_values()
        {
            using var runtime = new FxRuntime();
            FxRecipe recipe = Recipe("frame");
            FxInstanceId firstId = runtime.CreateInstance(recipe, seed: 22);
            FxInstanceId secondId = runtime.CreateInstance(Recipe("other"), seed: 23);
            Assert.True(runtime.ResizeInstance(firstId, new FxSurfaceSize(240, 120)));
            Assert.True(runtime.ResizeInstance(secondId, new FxSurfaceSize(640, 360)));
            Assert.True(runtime.Start(firstId));
            Assert.True(runtime.Start(secondId));
            Assert.True(runtime.Advance(0.1));

            Assert.True(runtime.TryGetRenderFrame(firstId, out FxRenderFrame? firstFrame));
            Assert.True(runtime.TryGetRenderFrame(secondId, out FxRenderFrame? secondFrame));
            Assert.Equal(firstId, firstFrame!.InstanceId);
            Assert.Equal("frame", firstFrame.RecipeId);
            Assert.Equal(240, firstFrame.SurfaceSize.Width);
            Assert.Equal(640, secondFrame!.SurfaceSize.Width);
            Assert.Equal("#224466", firstFrame.RecipePalette.Span[0]);
            Assert.Equal(1, firstFrame.Layers.Length);
            Assert.Equal(FxShape.Ring, firstFrame.Layers.Span[0].Shape);
            Assert.Equal("#224466", firstFrame.Layers.Span[0].Palette.Span[0]);
            Assert.NotEmpty(firstFrame.Layers.Span[0].Particles.ToArray());

            FxRenderFrame captured = firstFrame;
            recipe.Layers[0].Shape = FxShape.Glyph;
            Assert.True(runtime.Advance(0.1));
            Assert.True(runtime.TryGetRenderFrame(firstId, out FxRenderFrame? laterFrame));
            Assert.Equal(FxShape.Ring, captured.Layers.Span[0].Shape);
            Assert.Equal(FxShape.Ring, laterFrame!.Layers.Span[0].Shape);

            Assert.True(runtime.DestroyInstance(firstId));
            Assert.False(runtime.TryGetRenderFrame(firstId, out FxRenderFrame? destroyed));
            Assert.Null(destroyed);
            Assert.True(runtime.TryGetRenderFrame(secondId, out _));
        }

        [Fact]
        public void Pointer_input_reaches_only_the_target_instance_and_triggers_recipe_bursts()
        {
            using var runtime = new FxRuntime();
            FxRecipe burstRecipe = Recipe("pointer-burst");
            burstRecipe.Layers[0].BurstOnClick = 3;
            FxInstanceId first = runtime.CreateInstance(burstRecipe, seed: 30);
            FxInstanceId second = runtime.CreateInstance(Recipe("no-pointer"), seed: 31);
            Assert.True(runtime.ResizeInstance(first, new FxSurfaceSize(100, 80)));
            Assert.True(runtime.ResizeInstance(second, new FxSurfaceSize(100, 80)));

            Assert.True(runtime.SetPointer(first, 25, 35, inside: true, pressed: true));
            Assert.True(runtime.TryGetRenderFrame(first, out FxRenderFrame? firstFrame));
            Assert.Equal(3, firstFrame!.Layers.Span[0].Particles.Length);
            Assert.True(runtime.TryGetRenderFrame(second, out FxRenderFrame? secondFrame));
            Assert.Empty(secondFrame!.Layers.Span[0].Particles.ToArray());

            Assert.True(runtime.SetPointer(first, 25, 35, inside: true, pressed: false));
            Assert.True(runtime.SetPointer(first, 25, 35, inside: true, pressed: true));
            Assert.True(runtime.TryGetRenderFrame(first, out FxRenderFrame? repeatedBurst));
            Assert.Equal(6, repeatedBurst!.Layers.Span[0].Particles.Length);
            Assert.True(runtime.SetPointer(first, 0, 0, inside: false));
        }

        [Fact]
        public void Core_and_runtime_assemblies_have_no_wpf_or_kuid_references()
        {
            string[] forbidden = { "PresentationCore", "PresentationFramework", "WindowsBase", "WindowsForms", "KUID" };
            foreach (System.Reflection.Assembly assembly in new[] { typeof(FxSimulation).Assembly, typeof(FxRuntime).Assembly })
            {
                string[] references = assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? "").ToArray();
                foreach (string dependency in forbidden)
                    Assert.DoesNotContain(references, reference => string.Equals(reference, dependency, StringComparison.OrdinalIgnoreCase));
            }
        }

        private static FxRecipe Recipe(string id) => new()
        {
            Id = id,
            Warmup = 0,
            Colors = { "#224466" },
            Surfaces = { new FxSurface { Kind = FxSurfaceKind.Breath, Color = "#224466" } },
            Layers =
            {
                new FxLayer
                {
                    Shape = FxShape.Ring,
                    Colors = { "#224466" },
                    SizeMin = 4,
                    SizeMax = 4,
                    Rate = 80,
                    Max = 20,
                    LifeMin = 10,
                    LifeMax = 10,
                    SpeedMin = 0,
                    SpeedMax = 0,
                    Trail = 2
                }
            }
        };
    }
}
