using System;
using System.Collections.Generic;
using System.Linq;
using KUID.Services.Fx;

namespace KUID.Services.Fx.Runtime
{
    /// <summary>Surface-local simulation units. A size is usable when both dimensions are finite and at least one unit.</summary>
    public readonly record struct FxSurfaceSize(double Width, double Height)
    {
        public bool IsValid =>
            double.IsFinite(Width) && double.IsFinite(Height) && Width >= 1 && Height >= 1;

        public static FxSurfaceSize Empty => new(0, 0);
    }

    /// <summary>Immutable point copied from simulation state.</summary>
    public readonly record struct FxRenderPoint(double X, double Y);

    /// <summary>Immutable particle values prepared for a renderer. Curve-adjusted opacity and size are already resolved.</summary>
    public readonly record struct FxRenderParticle(
        double X,
        double Y,
        double VelocityX,
        double VelocityY,
        double Size,
        double Opacity,
        double Age,
        double Life,
        double Rotation,
        int ColorIndex,
        int GlyphSeed,
        ReadOnlyMemory<FxRenderPoint> Trail);

    /// <summary>Immutable visual properties and particle buffer for one simulated layer.</summary>
    public sealed class FxRenderLayer
    {
        public FxShape Shape { get; }
        public ReadOnlyMemory<string> Palette { get; }
        public bool Halo { get; }
        public double LineWidth { get; }
        public int Sides { get; }
        public string Glyphs { get; }
        public int TrailLength { get; }
        public double LinkDistance { get; }
        public double LinkAlpha { get; }
        public double GlowIntensity { get; }
        public double ColorCycleSpeed { get; }
        public int TailLength { get; }
        public ReadOnlyMemory<FxRenderParticle> Particles { get; }

        internal FxRenderLayer(FxLayerState state)
        {
            FxLayer definition = state.Def;
            Shape = definition.Shape;
            Palette = state.Palette.ToArray();
            Halo = definition.Halo;
            LineWidth = definition.LineWidth;
            Sides = definition.Sides;
            Glyphs = definition.Glyphs;
            TrailLength = definition.Trail;
            LinkDistance = definition.LinkDistance;
            LinkAlpha = definition.LinkAlpha;
            GlowIntensity = definition.GlowIntensity;
            ColorCycleSpeed = definition.ColorCycleSpeed;
            TailLength = definition.TailLength;

            ReadOnlySpan<FxParticle> particles = state.Particles;
            int totalTrailPoints = 0;
            for (int i = 0; i < particles.Length; i++)
            {
                ref readonly FxParticle particle = ref particles[i];
                if (particle.Trail != null && particle.TrailN > 0)
                    totalTrailPoints += Math.Min(particle.TrailN, particle.Trail.Length / 2);
            }

            var prepared = new FxRenderParticle[particles.Length];
            FxRenderPoint[] trailBuffer = totalTrailPoints == 0
                ? Array.Empty<FxRenderPoint>()
                : new FxRenderPoint[totalTrailPoints];
            int trailOffset = 0;
            for (int i = 0; i < particles.Length; i++)
            {
                ref readonly FxParticle particle = ref particles[i];
                ReadOnlyMemory<FxRenderPoint> trail = ReadOnlyMemory<FxRenderPoint>.Empty;
                if (particle.Trail != null && particle.TrailN > 0)
                {
                    int pointCount = Math.Min(particle.TrailN, particle.Trail.Length / 2);
                    for (int point = 0; point < pointCount; point++)
                        trailBuffer[trailOffset + point] = new FxRenderPoint(
                            particle.Trail[point * 2], particle.Trail[point * 2 + 1]);
                    trail = new ReadOnlyMemory<FxRenderPoint>(trailBuffer, trailOffset, pointCount);
                    trailOffset += pointCount;
                }

                prepared[i] = new FxRenderParticle(
                    particle.X,
                    particle.Y,
                    particle.VX,
                    particle.VY,
                    particle.Size * FxSimulation.SizeAt(definition, particle),
                    FxSimulation.AlphaAt(definition, particle),
                    particle.Age,
                    particle.Life,
                    particle.Rot,
                    particle.Color,
                    particle.GlyphSeed,
                    trail);
            }

            Particles = prepared;
        }
    }

    /// <summary>Immutable visual properties for one recipe surface effect.</summary>
    public readonly record struct FxRenderSurface(
        FxSurfaceKind Kind,
        string Color,
        double Speed,
        double Opacity,
        double Width,
        double Frequency,
        double Amplitude,
        int Segments,
        bool ClickBolt = false);

    /// <summary>
    /// Read-only render input captured from one simulation at a single owner-thread instant.
    /// It contains no WPF objects and cannot mutate the simulation that produced it.
    /// </summary>
    public sealed class FxRenderFrame
    {
        public FxInstanceId InstanceId { get; }
        public string RecipeId { get; }
        public double Time { get; }
        public FxSurfaceSize SurfaceSize { get; }
        public ReadOnlyMemory<string> RecipePalette { get; }
        public ReadOnlyMemory<FxRenderLayer> Layers { get; }
        public ReadOnlyMemory<FxRenderSurface> Surfaces { get; }

        /// <summary>Último clic recibido (en tiempo de simulación): permite dibujar efectos puntuales, como el rayo de la tormenta.</summary>
        public int ClickCount { get; }
        public double ClickTime { get; }
        public double ClickX { get; }
        public double ClickY { get; }

        internal FxRenderFrame(FxInstanceId instanceId, string recipeId, FxSimulation simulation)
        {
            InstanceId = instanceId;
            RecipeId = recipeId;
            Time = simulation.Time;
            ClickCount = simulation.ClickCount;
            ClickTime = simulation.ClickTime;
            ClickX = simulation.ClickX;
            ClickY = simulation.ClickY;
            SurfaceSize = new FxSurfaceSize(simulation.Width, simulation.Height);
            RecipePalette = simulation.Recipe.Colors.Count > 0
                ? simulation.Recipe.Colors.ToArray()
                : new[] { "#FFFFFF" };

            IReadOnlyList<FxLayerState> simulationLayers = simulation.Layers;
            var layers = new FxRenderLayer[simulationLayers.Count];
            for (int i = 0; i < simulationLayers.Count; i++)
                layers[i] = new FxRenderLayer(simulationLayers[i]);
            Layers = layers;

            IReadOnlyList<FxSurface> definitions = simulation.Recipe.Surfaces;
            var surfaces = new FxRenderSurface[definitions.Count];
            for (int i = 0; i < definitions.Count; i++)
            {
                FxSurface surface = definitions[i];
                surfaces[i] = new FxRenderSurface(
                    surface.Kind, surface.Color, surface.Speed, surface.Alpha, surface.Width,
                    surface.Frequency, surface.Amplitude, surface.Segments, surface.ClickBolt);
            }
            Surfaces = surfaces;
        }
    }
}
