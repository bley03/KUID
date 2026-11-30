using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;
using KUID.Views.FxRenderer;
using Xunit;

namespace KUID.Tests
{
    public class FxRenderVisualTests
    {
        [Fact]
        public void Renderer_draws_all_particle_shapes_and_surface_effects_to_an_offscreen_bitmap()
        {
            FxRenderFrame frame;
            using (var runtime = new FxRuntime())
            {
                FxRecipe recipe = Recipe();
                FxInstanceId id = runtime.CreateInstance(recipe, seed: 50);
                Assert.True(runtime.ResizeInstance(id, new FxSurfaceSize(160, 120)));
                Assert.True(runtime.Start(id));
                Assert.True(runtime.Advance(0.1));
                Assert.True(runtime.TryGetRenderFrame(id, out FxRenderFrame? snapshot));
                frame = snapshot!;
                Assert.All(frame.Layers.ToArray(), layer => Assert.NotEmpty(layer.Particles.ToArray()));
            }

            Exception? renderError = null;
            bool hasVisiblePixels = false;
            var renderThread = new Thread(() =>
            {
                try
                {
                    var visual = new FxRenderVisual();
                    visual.SetFrames(new[] { frame });
                    visual.Measure(new Size(160, 120));
                    visual.Arrange(new Rect(0, 0, 160, 120));
                    visual.UpdateLayout();

                    var bitmap = new RenderTargetBitmap(160, 120, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(visual);
                    var pixels = new byte[160 * 120 * 4];
                    bitmap.CopyPixels(pixels, 160 * 4, 0);
                    hasVisiblePixels = Enumerable.Range(0, 160 * 120).Any(index => pixels[index * 4 + 3] != 0);
                }
                catch (Exception ex) { renderError = ex; }
            });

            renderThread.SetApartmentState(ApartmentState.STA);
            renderThread.Start();
            renderThread.Join();

            Assert.Null(renderError);
            Assert.True(hasVisiblePixels);
        }

        private static FxRecipe Recipe() => new()
        {
            Id = "renderer-offscreen-test",
            Warmup = 0,
            Colors = { "#25D9FF", "#A855F7" },
            Surfaces =
            {
                new FxSurface { Kind = FxSurfaceKind.Sweep, Color = "#25D9FF" },
                new FxSurface { Kind = FxSurfaceKind.FrameComet, Color = "#A855F7" },
                new FxSurface { Kind = FxSurfaceKind.Breath, Color = "#25D9FF" }
            },
            Layers =
            {
                Layer(FxShape.Dot), Layer(FxShape.Glow), Layer(FxShape.Streak), Layer(FxShape.Ring),
                Layer(FxShape.Spark), Layer(FxShape.Poly)
            }
        };

        [Fact]
        public void Renderer_draws_extended_shapes_and_surfaces()
        {
            FxRenderFrame[] frames;
            using (var runtime = new FxRuntime())
            {
                FxRecipe recipe = new()
                {
                    Id = "renderer-extended-test", Warmup = 0, Colors = { "#25D9FF", "#A855F7" },
                    Surfaces =
                    {
                        new FxSurface { Kind = FxSurfaceKind.Wave },
                        new FxSurface { Kind = FxSurfaceKind.Aurora },
                        new FxSurface { Kind = FxSurfaceKind.Fog }
                    },
                    Layers = { Layer(FxShape.Flake), Layer(FxShape.Petal), Layer(FxShape.Cloud), Layer(FxShape.Lightning) }
                };
                FxInstanceId id = runtime.CreateInstance(recipe, seed: 72);
                Assert.True(runtime.ResizeInstance(id, new FxSurfaceSize(160, 120)));
                Assert.True(runtime.Start(id));
                FxRecipe lightning = new() { Id = "renderer-lightning-surface", Warmup = 0,
                    Surfaces = { new FxSurface { Kind = FxSurfaceKind.Lightning, Frequency = 3 } } };
                FxInstanceId lightningId = runtime.CreateInstance(lightning, seed: 73);
                Assert.True(runtime.ResizeInstance(lightningId, new FxSurfaceSize(160, 120)));
                Assert.True(runtime.Start(lightningId));
                Assert.True(runtime.Advance(0.2));
                Assert.True(runtime.TryGetRenderFrame(id, out FxRenderFrame? snapshot));
                Assert.True(runtime.TryGetRenderFrame(lightningId, out FxRenderFrame? lightningSnapshot));
                frames = new[] { snapshot!, lightningSnapshot! };
            }

            Exception? renderError = null;
            bool hasVisiblePixels = false;
            var thread = new Thread(() =>
            {
                try
                {
                    var visual = new FxRenderVisual();
                    visual.SetFrames(frames);
                    visual.Measure(new Size(160, 120));
                    visual.Arrange(new Rect(0, 0, 160, 120));
                    visual.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(160, 120, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(visual);
                    var pixels = new byte[160 * 120 * 4];
                    bitmap.CopyPixels(pixels, 160 * 4, 0);
                    hasVisiblePixels = Enumerable.Range(0, 160 * 120).Any(index => pixels[index * 4 + 3] != 0);
                }
                catch (Exception ex) { renderError = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(renderError);
            Assert.True(hasVisiblePixels);
        }

        private static FxLayer Layer(FxShape shape) => new()
        {
            Shape = shape,
            Region = FxRegion.Center,
            Rate = 40,
            Max = 8,
            SizeMin = 5,
            SizeMax = 5,
            LifeMin = 10,
            LifeMax = 10,
            SpeedMin = 0,
            SpeedMax = 0,
            Trail = 3,
            LinkDistance = 30,
            Glyphs = "K"
        };
    }
}
