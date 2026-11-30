using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using KUID.Services;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;

namespace KUID.Views.FxRenderer
{
    /// <summary>WPF drawing adapter for immutable Runtime frames. It does not own simulations or instance lifetimes.</summary>
    public sealed class FxRenderVisual : FrameworkElement
    {
        private IReadOnlyList<FxRenderFrame> _frames = Array.Empty<FxRenderFrame>();
        private readonly Dictionary<Guid, FrameResources> _resources = new();
        private readonly HashSet<Guid> _renderFailuresLogged = new();
        private readonly Typeface _glyphTypeface = new("Segoe UI");
        private long _metricsWindowStart = Stopwatch.GetTimestamp();
        private long _renderTicks;
        private long _renderAllocatedBytes;
        private long _drawOperations;
        private long _particles;
        private long _trailSegments;
        private long _linkChecks;
        private int _renderCount;

        public FxRenderVisual()
        {
            IsHitTestVisible = false;
            Focusable = false;
        }

        public void SetFrames(IReadOnlyList<FxRenderFrame>? frames)
        {
            _frames = frames ?? Array.Empty<FxRenderFrame>();
            bool resourcesChanged = false;
            foreach (FxRenderFrame frame in _frames)
            {
                Guid key = frame.InstanceId.Value;
                if (!_resources.ContainsKey(key))
                {
                    _resources.Add(key, new FrameResources(frame));
                    resourcesChanged = true;
                }
            }

            if (resourcesChanged || _resources.Count != _frames.Count)
            {
                var alive = new HashSet<Guid>();
                foreach (FxRenderFrame frame in _frames) alive.Add(frame.InstanceId.Value);
                foreach (Guid key in _resources.Keys.Where(key => !alive.Contains(key)).ToArray())
                {
                    _resources.Remove(key);
                    _renderFailuresLogged.Remove(key);
                }
            }

            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (ActualWidth < 1 || ActualHeight < 1) return;

            long started = Stopwatch.GetTimestamp();
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var metrics = new RenderMetrics();
            try
            {
                double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                foreach (FxRenderFrame frame in _frames)
                {
                    if (_renderFailuresLogged.Contains(frame.InstanceId.Value)) continue;
                    if (!_resources.TryGetValue(frame.InstanceId.Value, out FrameResources? resources)) continue;
                    try { RenderFrame(drawingContext, frame, resources, pixelsPerDip, ref metrics); }
                    catch (Exception ex)
                    {
                        if (_renderFailuresLogged.Add(frame.InstanceId.Value))
                            Logger.Error($"FX RENDERER: error dibujando instancia {frame.InstanceId}; se limita el registro a una sola entrada.", ex);
                    }
                }
            }
            finally
            {
                RecordMetrics(metrics, Stopwatch.GetTimestamp() - started,
                    GC.GetAllocatedBytesForCurrentThread() - allocatedBefore);
            }
        }

        private static void RenderFrame(DrawingContext dc, FxRenderFrame frame,
            FrameResources resources, double pixelsPerDip, ref RenderMetrics metrics)
        {
            ReadOnlySpan<FxRenderSurface> surfaces = frame.Surfaces.Span;
            for (int i = 0; i < surfaces.Length && i < resources.Surfaces.Length; i++)
                RenderSurface(dc, surfaces[i], resources.Surfaces[i], frame.Time, i,
                    frame.SurfaceSize.Width, frame.SurfaceSize.Height, frame, ref metrics);

            ReadOnlySpan<FxRenderLayer> layers = frame.Layers.Span;
            for (int i = 0; i < layers.Length && i < resources.Layers.Length; i++)
                RenderLayer(dc, layers[i], resources.Layers[i], pixelsPerDip, frame.SurfaceSize.Height, ref metrics);
        }

        private static void RenderLayer(DrawingContext dc, FxRenderLayer layer,
            LayerResources resources, double pixelsPerDip, double surfaceHeight, ref RenderMetrics metrics)
        {
            ReadOnlySpan<FxRenderParticle> particles = layer.Particles.Span;
            if (particles.Length == 0) return;

            if (layer.LinkDistance > 0 && particles.Length > 1)
                RenderLinks(dc, layer, resources, particles, ref metrics);
            if (layer.Shape == FxShape.Blob && particles.Length > 1)
                RenderBlobNecks(dc, resources, particles, ref metrics);   // puentes de cera entre manchas que se acercan

            for (int i = 0; i < particles.Length; i++)
            {
                ref readonly FxRenderParticle particle = ref particles[i];
                double alpha = Math.Clamp(particle.Opacity, 0, 1);
                if (alpha < 0.03) continue;
                metrics.Particles++;

                int colorIndex = Math.Clamp(particle.ColorIndex, 0, resources.Colors.Length - 1);
                if (layer.ColorCycleSpeed > 0 && resources.Colors.Length > 1)
                    colorIndex = (colorIndex + (int)(particle.Age * layer.ColorCycleSpeed)) % resources.Colors.Length;
                Brush brush = resources.Colors[colorIndex];
                Pen pen = resources.Pens[colorIndex];
                double radius = Math.Max(0.1, particle.Size);
                double glowScale = Math.Clamp(Math.Sqrt(layer.GlowIntensity), 0.25, 2.0);
                var point = new Point(particle.X, particle.Y);

                ReadOnlySpan<FxRenderPoint> trail = particle.Trail.Span;
                if (trail.Length > 0 && layer.Shape != FxShape.Glyph)
                {
                    Point previous = point;
                    for (int index = 0; index < trail.Length; index++)
                    {
                        double trailAlpha = alpha * (1.0 - (index + 1.0) / (trail.Length + 1.0)) * 0.8;
                        if (trailAlpha >= 0.03)
                        {
                            FxRenderPoint item = trail[index];
                            dc.PushOpacity(trailAlpha);
                            dc.DrawLine(pen, previous, new Point(item.X, item.Y));
                            metrics.TrailSegments++;
                            metrics.DrawOperations++;
                            dc.Pop();
                        }
                        previous = new Point(trail[index].X, trail[index].Y);
                    }
                }

                dc.PushOpacity(alpha);
                switch (layer.Shape)
                {
                    case FxShape.Dot:
                        if (layer.Halo)
                        {
                            dc.DrawEllipse(resources.Glows[colorIndex], null, point, radius * 3.4 * glowScale, radius * 3.4 * glowScale);
                            metrics.DrawOperations++;
                        }
                        dc.DrawEllipse(brush, null, point, radius, radius);
                        metrics.DrawOperations++;
                        break;
                    case FxShape.Glow:
                        dc.DrawEllipse(resources.Glows[colorIndex], null, point, radius * glowScale, radius * glowScale);
                        metrics.DrawOperations++;
                        break;
                    case FxShape.Streak:
                    {
                        double speed = Math.Sqrt(particle.VelocityX * particle.VelocityX + particle.VelocityY * particle.VelocityY) + 0.001;
                        // Give rain and other fast streaks a visible tail while keeping short sparks compact.
                        double length = Math.Clamp(radius * 2.4 + speed * 0.075, radius * 2.4, 72);
                        dc.DrawLine(pen, point, new Point(
                            particle.X - particle.VelocityX / speed * length,
                            particle.Y - particle.VelocityY / speed * length));
                        metrics.DrawOperations++;
                        if (layer.Halo)
                        {
                            // Cabeza brillante: la gota deja de ser una raya plana y gana un punto de luz.
                            double headRadius = Math.Max(2.2, layer.LineWidth * 2.6) * glowScale;
                            dc.DrawEllipse(resources.Glows[colorIndex], null, point, headRadius, headRadius);
                            metrics.DrawOperations++;
                        }
                        break;
                    }
                    case FxShape.Ring:
                        if (layer.Halo) DrawBubble(dc, resources, pen, point, radius, colorIndex, ref metrics);
                        else
                        {
                            dc.DrawEllipse(null, pen, point, radius, radius);
                            metrics.DrawOperations++;
                        }
                        break;
                    case FxShape.Spark:
                    {
                        double angle = particle.Rotation * Math.PI / 180.0;
                        double cos = Math.Cos(angle) * radius * 1.7;
                        double sin = Math.Sin(angle) * radius * 1.7;
                        dc.DrawLine(pen, new Point(particle.X - cos, particle.Y - sin), new Point(particle.X + cos, particle.Y + sin));
                        dc.DrawLine(pen, new Point(particle.X + sin, particle.Y - cos), new Point(particle.X - sin, particle.Y + cos));
                        dc.DrawEllipse(brush, null, point, radius * 0.45, radius * 0.45);
                        metrics.DrawOperations += 3;
                        break;
                    }
                    case FxShape.Poly:
                        if (resources.Polygon != null)
                        {
                            double angle = particle.Rotation * Math.PI / 180.0;
                            double cos = Math.Cos(angle) * radius;
                            double sin = Math.Sin(angle) * radius;
                            dc.PushTransform(new MatrixTransform(new Matrix(cos, sin, -sin, cos, particle.X, particle.Y)));
                            dc.DrawGeometry(brush, null, resources.Polygon);
                            dc.Pop();
                            metrics.DrawOperations++;
                        }
                        break;
                    case FxShape.Glyph:
                        if (layer.TailLength > 0)
                            DrawGlyphColumn(dc, layer, resources, particle, colorIndex, pixelsPerDip, surfaceHeight, ref metrics);
                        else
                        {
                            DrawGlyph(dc, layer, resources, particle, colorIndex, pixelsPerDip);
                            metrics.DrawOperations++;
                        }
                        break;
                    case FxShape.Flake:
                        DrawFlake(dc, pen, point, radius, particle.Rotation, ref metrics);
                        break;
                    case FxShape.Petal:
                        DrawPetal(dc, resources, brush, particle, radius, colorIndex, ref metrics);
                        break;
                    case FxShape.Leaf:
                        DrawLeaf(dc, resources, brush, particle, radius, colorIndex, ref metrics);
                        break;
                    case FxShape.Crystal:
                        DrawCrystal(dc, layer, resources, brush, particle, radius, colorIndex, ref metrics);
                        break;
                    case FxShape.Blob:
                        DrawBlob(dc, resources, particle, radius, colorIndex, ref metrics);
                        break;
                    case FxShape.Cloud:
                        dc.DrawEllipse(resources.Glows[colorIndex], null, point, radius * 1.45 * glowScale, radius * glowScale);
                        dc.DrawEllipse(resources.Glows[colorIndex], null, new Point(particle.X - radius * 0.62, particle.Y + radius * 0.12), radius * glowScale, radius * 0.76 * glowScale);
                        dc.DrawEllipse(resources.Glows[colorIndex], null, new Point(particle.X + radius * 0.58, particle.Y + radius * 0.08), radius * 0.92 * glowScale, radius * 0.72 * glowScale);
                        metrics.DrawOperations += 3;
                        break;
                    case FxShape.Lightning:
                        DrawParticleLightning(dc, pen, point, radius, particle.GlyphSeed, ref metrics);
                        break;
                }
                dc.Pop();
            }
        }

        private static void RenderLinks(DrawingContext dc, FxRenderLayer layer,
            LayerResources resources, ReadOnlySpan<FxRenderParticle> particles, ref RenderMetrics metrics)
        {
            double limitSquared = layer.LinkDistance * layer.LinkDistance;
            metrics.LinkChecks += (long)particles.Length * (particles.Length - 1) / 2;
            for (int i = 0; i < particles.Length; i++)
            {
                for (int j = i + 1; j < particles.Length; j++)
                {
                    double dx = particles[i].X - particles[j].X;
                    double dy = particles[i].Y - particles[j].Y;
                    double distanceSquared = dx * dx + dy * dy;
                    if (distanceSquared >= limitSquared) continue;

                    double alpha = (1 - Math.Sqrt(distanceSquared) / layer.LinkDistance) *
                        layer.LinkAlpha * Math.Min(particles[i].Opacity, particles[j].Opacity);
                    if (alpha < 0.03) continue;
                    dc.PushOpacity(Math.Clamp(alpha, 0, 1));
                    dc.DrawLine(resources.Pens[0], new Point(particles[i].X, particles[i].Y),
                        new Point(particles[j].X, particles[j].Y));
                    dc.Pop();
                    metrics.DrawOperations++;
                }
            }
        }

        // ── Formas de la tienda v2 ───────────────────────────────────────────

        /// <summary>Burbuja: velo interior suave, aro definido y dos reflejos especulares.</summary>
        private static void DrawBubble(DrawingContext dc, LayerResources resources, Pen pen, Point center,
            double radius, int colorIndex, ref RenderMetrics metrics)
        {
            dc.PushOpacity(0.3);
            dc.DrawEllipse(resources.Glows[colorIndex], null, center, radius * 1.04, radius * 1.04);
            dc.Pop();
            dc.DrawEllipse(null, pen, center, radius, radius);

            Brush specular = resources.Heads[colorIndex];
            var highlight = new Point(center.X - radius * 0.40, center.Y - radius * 0.42);
            dc.PushOpacity(0.9);
            dc.PushTransform(new RotateTransform(-38, highlight.X, highlight.Y));
            dc.DrawEllipse(specular, null, highlight, radius * 0.26, radius * 0.11);
            dc.Pop();
            dc.DrawEllipse(specular, null, new Point(center.X + radius * 0.46, center.Y + radius * 0.40), radius * 0.07, radius * 0.07);
            dc.Pop();
            metrics.DrawOperations += 5;
        }

        /// <summary>Pétalo en forma de lágrima que se voltea al caer (el ancho oscila como si girase en 3D).</summary>
        private static void DrawPetal(DrawingContext dc, LayerResources resources, Brush brush, FxRenderParticle particle,
            double radius, int colorIndex, ref RenderMetrics metrics)
        {
            if (resources.PetalBody == null || resources.PetalVein == null) return;
            double flip = 0.42 + 0.58 * Math.Abs(Math.Cos(particle.Age * 1.3 + particle.GlyphSeed * 0.013));
            dc.PushTransform(new MatrixTransform(TumbleMatrix(particle, radius * 1.65 * flip, radius * 1.65)));
            dc.DrawGeometry(brush, null, resources.PetalBody);
            dc.DrawGeometry(null, resources.PetalPens[colorIndex], resources.PetalVein);
            dc.Pop();
            metrics.DrawOperations += 2;
        }

        /// <summary>Hoja con silueta definida, tallo y nervadura sutil; gira y cabecea mientras cae.</summary>
        private static void DrawLeaf(DrawingContext dc, LayerResources resources, Brush brush, FxRenderParticle particle,
            double radius, int colorIndex, ref RenderMetrics metrics)
        {
            if (resources.LeafBody == null || resources.LeafVeins == null) return;
            double flip = 0.34 + 0.66 * Math.Abs(Math.Cos(particle.Age * 1.1 + particle.GlyphSeed * 0.017));
            dc.PushTransform(new MatrixTransform(TumbleMatrix(particle, radius * 1.1 * flip, radius * 1.1)));
            dc.DrawGeometry(brush, null, resources.LeafBody);
            dc.DrawGeometry(null, resources.LeafPens[colorIndex], resources.LeafVeins);
            dc.Pop();
            metrics.DrawOperations += 2;
        }

        /// <summary>Cristal de hielo facetado (prisma hexagonal alargado) que gira despacio.</summary>
        private static void DrawCrystal(DrawingContext dc, FxRenderLayer layer, LayerResources resources, Brush brush,
            FxRenderParticle particle, double radius, int colorIndex, ref RenderMetrics metrics)
        {
            if (resources.CrystalBody == null || resources.CrystalFacets == null) return;
            if (layer.Halo)
            {
                dc.PushOpacity(0.45);
                dc.DrawEllipse(resources.Glows[colorIndex], null, new Point(particle.X, particle.Y), radius * 2.3, radius * 2.3);
                dc.Pop();
                metrics.DrawOperations++;
            }
            double flip = 0.5 + 0.5 * Math.Abs(Math.Cos(particle.Age * 0.45 + particle.GlyphSeed * 0.011));
            dc.PushTransform(new MatrixTransform(TumbleMatrix(particle, radius * 0.95 * flip, radius * 1.3)));
            dc.PushOpacity(0.26);
            dc.DrawGeometry(brush, null, resources.CrystalBody);
            dc.Pop();
            dc.DrawGeometry(null, resources.CrystalPens[colorIndex], resources.CrystalBody);
            dc.DrawGeometry(null, resources.CrystalFacetPens[colorIndex], resources.CrystalFacets);
            dc.Pop();
            metrics.DrawOperations += 4;
        }

        /// <summary>Mancha de cera: se estira con la velocidad vertical y «respira» para parecer blanda.</summary>
        private static void DrawBlob(DrawingContext dc, LayerResources resources, FxRenderParticle particle,
            double radius, int colorIndex, ref RenderMetrics metrics)
        {
            double wobble = particle.Age * 0.9 + particle.GlyphSeed * 0.0021;
            double stretch = 1.0 + Math.Min(0.28, Math.Abs(particle.VelocityY) / 110.0);
            double rx = radius * (1.0 + 0.09 * Math.Sin(wobble)) / Math.Sqrt(stretch);
            double ry = radius * (1.0 + 0.09 * Math.Cos(wobble * 1.17)) * stretch;
            dc.DrawEllipse(resources.BlobBrushes[colorIndex], null, new Point(particle.X, particle.Y), rx, ry);
            metrics.DrawOperations++;
        }

        /// <summary>
        /// Fusión de manchas: entre dos manchas cercanas se dibujan elipses intermedias cada vez más gruesas cuanto más
        /// se acercan, de modo que se estiran, se unen por un cuello y se separan de nuevo (sin asignar objetos por frame).
        /// </summary>
        private static void RenderBlobNecks(DrawingContext dc, LayerResources resources,
            ReadOnlySpan<FxRenderParticle> particles, ref RenderMetrics metrics)
        {
            int count = Math.Min(particles.Length, 24);
            for (int i = 0; i < count; i++)
            {
                for (int j = i + 1; j < count; j++)
                {
                    double dx = particles[j].X - particles[i].X;
                    double dy = particles[j].Y - particles[i].Y;
                    double distance = Math.Sqrt(dx * dx + dy * dy);
                    double ri = particles[i].Size, rj = particles[j].Size;
                    double reach = (ri + rj) * 1.28;
                    if (distance >= reach || distance < 0.5) continue;

                    double closeness = 1.0 - distance / reach;                       // 0 = se rozan, 1 = solapadas
                    double neck = 0.34 + 0.56 * closeness;
                    double opacity = Math.Min(particles[i].Opacity, particles[j].Opacity);
                    if (opacity < 0.03) continue;
                    int colorIndex = Math.Clamp(particles[i].ColorIndex, 0, resources.BlobBrushes.Length - 1);

                    dc.PushOpacity(Math.Clamp(opacity, 0, 1));
                    for (int step = 1; step <= 4; step++)
                    {
                        double t = step / 5.0;
                        double r = (ri + (rj - ri) * t) * neck * (0.86 + 0.14 * Math.Sin(t * Math.PI));
                        dc.DrawEllipse(resources.BlobBrushes[colorIndex], null,
                            new Point(particles[i].X + dx * t, particles[i].Y + dy * t), r, r);
                        metrics.DrawOperations++;
                    }
                    dc.Pop();
                }
            }
        }

        /// <summary>Columna tipo Matrix: cabeza casi blanca y cola de caracteres que se desvanece hacia arriba.</summary>
        private static void DrawGlyphColumn(DrawingContext dc, FxRenderLayer layer, LayerResources resources,
            FxRenderParticle particle, int colorIndex, double pixelsPerDip, double surfaceHeight, ref RenderMetrics metrics)
        {
            string glyphs = string.IsNullOrEmpty(layer.Glyphs) ? "01" : layer.Glyphs;
            int tail = Math.Clamp(layer.TailLength, 1, 24);
            double step = Math.Max(6.0, particle.Size * 1.08);
            double scale = Math.Max(0.3, particle.Size / 14.0);

            for (int k = 0; k <= tail; k++)
            {
                double y = particle.Y - k * step;
                if (y < -step) break;                       // k crece hacia arriba: ya no hay nada visible
                if (y > surfaceHeight + step) continue;

                double fade = k == 0 ? 1.0 : Math.Pow(1.0 - (k - 1.0) / tail, 1.5) * 0.8;
                if (fade < 0.04) continue;

                int tick = (int)(particle.Age * (k == 0 ? 10 : 3));
                char character = glyphs[Math.Abs(particle.GlyphSeed * 31 + k * 17 + tick * (k + 1)) % glyphs.Length];
                bool head = k == 0;
                FormattedText text = GetGlyphText(resources, character,
                    head ? colorIndex + resources.Colors.Length : colorIndex,
                    head ? resources.Heads[colorIndex] : resources.Colors[colorIndex], pixelsPerDip);

                dc.PushOpacity(fade);
                dc.PushTransform(new MatrixTransform(scale, 0, 0, scale,
                    particle.X - text.Width * scale * 0.5, y - text.Height * scale * 0.5));
                dc.DrawText(text, new Point(0, 0));
                dc.Pop();
                dc.Pop();
                metrics.DrawOperations++;
            }
        }

        private static FormattedText GetGlyphText(LayerResources resources, char character, int key, Brush brush, double pixelsPerDip)
        {
            var cacheKey = (character, key);
            if (!resources.Glyphs.TryGetValue(cacheKey, out FormattedText? text))
            {
                text = new FormattedText(character.ToString(), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, resources.GlyphTypeface, 14, brush, pixelsPerDip);
                if (resources.Glyphs.Count >= 400)
                {
                    foreach (var existing in resources.Glyphs.Keys)
                    {
                        resources.Glyphs.Remove(existing);
                        break;
                    }
                }
                resources.Glyphs[cacheKey] = text;
            }
            return text;
        }

        /// <summary>Escala (sx, sy), gira y traslada una geometría unitaria hasta la partícula.</summary>
        private static Matrix TumbleMatrix(FxRenderParticle particle, double sx, double sy)
        {
            double angle = particle.Rotation * Math.PI / 180.0;
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            return new Matrix(cos * sx, sin * sx, -sin * sy, cos * sy, particle.X, particle.Y);
        }

        private static void DrawGlyph(DrawingContext dc, FxRenderLayer layer, LayerResources resources,
            FxRenderParticle particle, int colorIndex, double pixelsPerDip)
        {
            string glyphs = string.IsNullOrEmpty(layer.Glyphs) ? "01" : layer.Glyphs;
            int characterIndex = (particle.GlyphSeed + (int)(particle.Age * 5)) % glyphs.Length;
            char character = glyphs[characterIndex];
            FormattedText text = GetGlyphText(resources, character, colorIndex, resources.Colors[colorIndex], pixelsPerDip);

            double scale = Math.Max(0.3, particle.Size / 14.0);
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale,
                particle.X - text.Width * scale * 0.5,
                particle.Y - text.Height * scale * 0.5));
            dc.DrawText(text, new Point(0, 0));
            dc.Pop();
        }

        private static void RenderSurface(DrawingContext dc, FxRenderSurface surface,
            SurfaceResources resources, double simulationTime, int index, double width, double height,
            FxRenderFrame frame, ref RenderMetrics metrics)
        {
            if (width < 1 || height < 1) return;
            double time = simulationTime * surface.Speed;
            double alpha = Math.Clamp(surface.Opacity, 0, 1);
            if (alpha < 0.03) return;

            switch (surface.Kind)
            {
                case FxSurfaceKind.Sweep:
                {
                    double band = width * 0.42;
                    double t = (time * 0.22 + index * 0.37) % 1.7;
                    if (t > 1) return;
                    double x = -band + (width + band * 2) * t;
                    dc.PushOpacity(alpha);
                    dc.PushTransform(new MatrixTransform(new Matrix(1, 0, -0.35, 1, 0.175 * height, 0)));
                    dc.DrawRectangle(resources.Sweep, null, new Rect(x, -2, band, height + 4));
                    dc.Pop();
                    metrics.DrawOperations++;
                    dc.Pop();
                    break;
                }
                case FxSurfaceKind.FrameComet:
                {
                    const double inset = 1.2;
                    double w = Math.Max(1, width - inset * 2);
                    double h = Math.Max(1, height - inset * 2);
                    double perimeter = 2 * (w + h);
                    double head = (time * perimeter / 7.0 + index * perimeter * 0.31) % perimeter;
                    double tail = perimeter * 0.2;
                    Point previous = Perimeter(head, w, h, inset);
                    const int segments = 16;
                    for (int segment = 1; segment <= segments; segment++)
                    {
                        Point current = Perimeter(head - segment * tail / segments, w, h, inset);
                        double segmentAlpha = alpha * (1.0 - (segment - 0.5) / segments);
                        dc.PushOpacity(segmentAlpha);
                        dc.DrawLine(resources.Pen, previous, current);
                        dc.Pop();
                        metrics.DrawOperations++;
                        previous = current;
                    }
                    dc.PushOpacity(alpha * 0.85);
                    Point center = Perimeter(head, w, h, inset);
                    dc.DrawEllipse(resources.Glow, null, center, surface.Width * 4.5, surface.Width * 4.5);
                    dc.Pop();
                    metrics.DrawOperations++;
                    break;
                }
                case FxSurfaceKind.Breath:
                {
                    double amount = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(time * 2.0));
                    double opacity = alpha * amount;
                    if (opacity < 0.03) return;
                    var rect = new Rect(1.5, 1.5, Math.Max(1, width - 3), Math.Max(1, height - 3));
                    dc.PushOpacity(opacity);
                    dc.DrawRoundedRectangle(null, resources.ThickPen, rect, 8, 8);
                    dc.DrawRoundedRectangle(null, resources.Pen, rect, 8, 8);
                    dc.Pop();
                    metrics.DrawOperations += 2;
                    break;
                }
                case FxSurfaceKind.Wave:
                {
                    Point center = new(width * 0.5, height * 0.5);
                    int rings = 3;
                    for (int ring = 0; ring < rings; ring++)
                    {
                        double phase = (time * surface.Frequency + ring / (double)rings) % 1.0;
                        double radius = phase * Math.Max(width, height) * 0.72;
                        double opacity = alpha * (1 - phase) * 0.75;
                        if (opacity < 0.03) continue;
                        dc.PushOpacity(opacity);
                        dc.DrawEllipse(null, resources.Pen, center, radius, radius * height / Math.Max(1, width));
                        dc.Pop();
                        metrics.DrawOperations++;
                    }
                    break;
                }
                case FxSurfaceKind.Lightning:
                {
                    double phase = (time * Math.Max(0.1, surface.Frequency) + index * 0.173) % 1.0;
                    double flash = phase < 0.09 ? 1.0 - phase / 0.09
                        : phase is >= 0.13 and < 0.18 ? 0.55 * (1.0 - (phase - 0.13) / 0.05) : 0;
                    if (flash > 0.03)
                    {
                        // Iluminación ambiental: el cielo se enciende un instante antes de que se vea el rayo.
                        dc.PushOpacity(Math.Clamp(alpha * flash * 0.2, 0, 1));
                        dc.DrawRectangle(resources.Flash, null, new Rect(0, 0, width, height));
                        dc.Pop();
                        metrics.DrawOperations++;
                        int seed = (int)Math.Floor(time * Math.Max(0.1, surface.Frequency) * 31.0) + index * 97;
                        DrawSurfaceLightning(dc, resources, width, height, surface, alpha * flash, seed, ref metrics);
                    }
                    if (surface.ClickBolt && frame.ClickCount > 0)
                        DrawClickBolt(dc, resources, width, height, surface, alpha, frame, ref metrics);
                    break;
                }
                case FxSurfaceKind.Vignette:
                {
                    // Viñeta de color en los bordes (escarcha, latido, niebla): respira muy despacio.
                    double breathe = 0.78 + 0.22 * Math.Sin(time * 1.1 + index);
                    dc.PushOpacity(Math.Clamp(alpha * breathe, 0, 1));
                    dc.DrawRectangle(resources.Vignette, null, new Rect(0, 0, width, height));
                    dc.Pop();
                    metrics.DrawOperations++;
                    break;
                }
                case FxSurfaceKind.Aurora:
                {
                    // Filled translucent sheets create broad auroral curtains, not a comb of isolated strokes.
                    int segments = Math.Clamp(surface.Segments, 18, 56);
                    for (int band = 0; band < 2; band++)
                    {
                        Geometry curtain = CreateAuroraCurtain(width, height, time, surface, band, segments);
                        dc.PushOpacity(alpha * (band == 0 ? 0.78 : 0.54));
                        dc.DrawGeometry(resources.AuroraBrush, null, curtain);
                        dc.Pop();
                        metrics.DrawOperations++;
                        DrawAuroraRays(dc, resources, width, height, time, surface, band, alpha, ref metrics);
                    }
                    break;
                }
                case FxSurfaceKind.Fog:
                {
                    double drift = (time * 13) % (width + surface.Amplitude * 2) - surface.Amplitude;
                    double cloudWidth = Math.Max(surface.Amplitude, width * 0.34);
                    dc.PushOpacity(alpha * 0.22);
                    for (int cloud = 0; cloud < 3; cloud++)
                    {
                        double x = (drift + cloud * width / 3.0) % (width + cloudWidth) - cloudWidth * 0.5;
                        double y = height * (0.26 + cloud * 0.23) + Math.Sin(time * 0.3 + cloud) * surface.Amplitude * 0.25;
                        dc.DrawEllipse(resources.Glow, null, new Point(x, y), cloudWidth, Math.Max(12, surface.Amplitude * 0.58));
                        metrics.DrawOperations++;
                    }
                    dc.Pop();
                    break;
                }
            }
        }

        private static void DrawFlake(DrawingContext dc, Pen pen, Point center, double radius, double rotation, ref RenderMetrics metrics)
        {
            double baseAngle = rotation * Math.PI / 180;
            for (int arm = 0; arm < 6; arm++)
            {
                double angle = baseAngle + arm * Math.PI / 3;
                double dx = Math.Cos(angle) * radius;
                double dy = Math.Sin(angle) * radius;
                dc.DrawLine(pen, center, new Point(center.X + dx, center.Y + dy));
                double bx = Math.Cos(angle) * radius * 0.58;
                double by = Math.Sin(angle) * radius * 0.58;
                for (int side = -1; side <= 1; side += 2)
                {
                    double branch = angle + side * Math.PI / 3;
                    dc.DrawLine(pen, new Point(center.X + bx, center.Y + by),
                        new Point(center.X + bx + Math.Cos(branch) * radius * 0.32, center.Y + by + Math.Sin(branch) * radius * 0.32));
                }
                metrics.DrawOperations += 3;
            }
        }

        private static void DrawParticleLightning(DrawingContext dc, Pen pen, Point center, double radius, int seed, ref RenderMetrics metrics)
        {
            Point previous = new(center.X, center.Y - radius);
            for (int segment = 1; segment <= 5; segment++)
            {
                double x = center.X + Math.Sin(seed * 12.9898 + segment * 78.233) * radius * 0.55;
                Point current = new(x, center.Y - radius + radius * 2 * segment / 5.0);
                dc.DrawLine(pen, previous, current);
                previous = current;
                metrics.DrawOperations++;
            }
        }

        private static void DrawSurfaceLightning(DrawingContext dc, SurfaceResources resources, double width, double height,
            FxRenderSurface surface, double alpha, int seed, ref RenderMetrics metrics)
        {
            int bolts = 2 + Math.Abs(seed % 2);
            int segments = Math.Clamp(surface.Segments, 8, 28);
            for (int bolt = 0; bolt < bolts; bolt++)
            {
                double startX = width * (0.14 + PositiveNoise(seed, bolt, 1) * 0.72);
                Point previous = new(startX, -height * 0.03);
                double drift = (PositiveNoise(seed, bolt, 2) - 0.5) * surface.Amplitude * 0.22;
                int branchCount = 0;
                for (int segment = 1; segment <= segments; segment++)
                {
                    double y = height * 1.06 * segment / segments;
                    double jitter = (PositiveNoise(seed, bolt, segment + 10) - 0.5) * surface.Amplitude * 0.42;
                    double x = Math.Clamp(previous.X + drift / segments + jitter, 0, width);
                    Point current = new(x, y);
                    DrawLightningStroke(dc, resources, previous, current, alpha, ref metrics);
                    if (branchCount < 2 && segment > 2 && segment < segments - 2 && PositiveNoise(seed, bolt, segment + 50) > 0.86)
                    {
                        branchCount++;
                        Point branchPrevious = current;
                        double direction = PositiveNoise(seed, bolt, branchCount + 80) < 0.5 ? -1 : 1;
                        int branchSegments = Math.Max(3, segments / 4);
                        for (int part = 1; part <= branchSegments; part++)
                        {
                            Point branchCurrent = new(
                                Math.Clamp(branchPrevious.X + direction * surface.Amplitude * 0.55 / branchSegments +
                                    (PositiveNoise(seed, part, branchCount + 90) - 0.5) * surface.Amplitude * 0.14, 0, width),
                                current.Y + height * 0.22 * part / branchSegments);
                            DrawLightningStroke(dc, resources, branchPrevious, branchCurrent, alpha * 0.72, ref metrics);
                            branchPrevious = branchCurrent;
                        }
                    }
                    previous = current;
                }
            }
        }

        private static void DrawLightningStroke(DrawingContext dc, SurfaceResources resources, Point start, Point end,
            double alpha, ref RenderMetrics metrics)
        {
            dc.PushOpacity(alpha * 0.32);
            dc.DrawLine(resources.ThickPen, start, end);
            dc.Pop();
            dc.PushOpacity(alpha);
            dc.DrawLine(resources.Pen, start, end);
            dc.Pop();
            metrics.DrawOperations += 2;
        }

        private static double PositiveNoise(int seed, int a, int b)
        {
            double value = Math.Sin(seed * 12.9898 + a * 78.233 + b * 37.719) * 43758.5453;
            return value - Math.Floor(value);
        }

        private static double AuroraBottom(double t, double height, double time, FxRenderSurface surface, int band)
        {
            double phase = band * 1.35;
            double broadWave = Math.Sin(t * Math.PI * 3.4 + time * surface.Frequency * 2.0 + phase);
            double narrowFold = Math.Sin(t * Math.PI * 8.0 - time * surface.Frequency * 1.4 + phase * 1.8);
            double baseline = height * (band == 0 ? 0.43 : 0.59);
            return Math.Clamp(baseline + broadWave * surface.Amplitude + narrowFold * surface.Amplitude * 0.18,
                height * 0.18, height * 0.94);
        }

        /// <summary>Rayos verticales dentro de la cortina: le dan el aspecto plisado de una aurora real.</summary>
        private static void DrawAuroraRays(DrawingContext dc, SurfaceResources resources, double width, double height,
            double time, FxRenderSurface surface, int band, double alpha, ref RenderMetrics metrics)
        {
            double phase = band * 1.35;
            double topY = height * (0.025 + band * 0.035);
            const int rays = 14;
            for (int i = 0; i < rays; i++)
            {
                double t = (i + 0.5) / rays;
                double intensity = 0.5 + 0.5 * Math.Sin(t * 29.0 + time * surface.Frequency * 3.0 + phase * 2.0);
                double opacity = alpha * (0.05 + 0.2 * intensity) * (band == 0 ? 1.0 : 0.7);
                if (opacity < 0.03) continue;
                double top = topY + Math.Sin(t * Math.PI * 3.0 + time * surface.Frequency + phase) * surface.Amplitude * 0.08;
                double bottom = AuroraBottom(t, height, time, surface, band);
                if (bottom - top < 6) continue;
                dc.PushOpacity(Math.Clamp(opacity * 3.2, 0, 1));
                dc.DrawLine(resources.RayPen, new Point(t * width, top), new Point(t * width, bottom));
                dc.Pop();
                metrics.DrawOperations++;
            }
        }

        /// <summary>Rayo extra al hacer clic: baja desde arriba hasta el punto pulsado, con ramas y un destello de impacto.</summary>
        private static void DrawClickBolt(DrawingContext dc, SurfaceResources resources, double width, double height,
            FxRenderSurface surface, double alpha, FxRenderFrame frame, ref RenderMetrics metrics)
        {
            double age = frame.Time - frame.ClickTime;
            if (age < 0 || age > 0.45) return;
            double f = age < 0.07 ? 1.0 : age < 0.12 ? 0.25 : age < 0.20 ? 0.85 : Math.Max(0, 1.0 - (age - 0.20) / 0.25);
            if (f < 0.03) return;

            dc.PushOpacity(Math.Clamp(alpha * f * 0.3, 0, 1));
            dc.DrawRectangle(resources.Flash, null, new Rect(0, 0, width, height));
            dc.Pop();
            metrics.DrawOperations++;

            int seed = frame.ClickCount * 977 + 13;   // la forma es estable durante los 0,45 s que dura
            double targetX = Math.Clamp(frame.ClickX, 0, width);
            double targetY = Math.Clamp(frame.ClickY, 0, height);
            double startX = Math.Clamp(targetX + (PositiveNoise(seed, 1, 1) - 0.5) * Math.Max(30, surface.Amplitude) * 0.8, 0, width);
            double startY = -height * 0.03;
            const int segments = 16;
            Point previous = new(startX, startY);
            int branches = 0;
            for (int i = 1; i <= segments; i++)
            {
                double t = i / (double)segments;
                double jitter = i < segments ? (PositiveNoise(seed, i, 2) - 0.5) * Math.Max(30, surface.Amplitude) * 0.30 * (1 - t * 0.4) : 0;
                Point current = new(Math.Clamp(startX + (targetX - startX) * t + jitter, 0, width), startY + (targetY - startY) * t);
                DrawLightningStroke(dc, resources, previous, current, alpha * f, ref metrics);

                if (branches < 2 && i > 2 && i < segments - 2 && PositiveNoise(seed, i, 3) > 0.8)
                {
                    branches++;
                    double direction = PositiveNoise(seed, i, 4) < 0.5 ? -1 : 1;
                    Point branchPrevious = current;
                    for (int part = 1; part <= 4; part++)
                    {
                        Point branchCurrent = new(
                            Math.Clamp(branchPrevious.X + direction * (8 + PositiveNoise(seed, part, i + 5) * 12), 0, width),
                            branchPrevious.Y + height * 0.05);
                        DrawLightningStroke(dc, resources, branchPrevious, branchCurrent, alpha * f * 0.7, ref metrics);
                        branchPrevious = branchCurrent;
                    }
                }
                previous = current;
            }

            dc.PushOpacity(Math.Clamp(alpha * f * 0.9, 0, 1));
            dc.DrawEllipse(resources.Glow, null, new Point(targetX, targetY), 20, 20);
            dc.Pop();
            metrics.DrawOperations++;
        }

        private static Geometry CreateAuroraCurtain(double width, double height, double time,
            FxRenderSurface surface, int band, int segments)
        {
            double phase = band * 1.35;
            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                double topY = height * (0.025 + band * 0.035);
                context.BeginFigure(new Point(0, topY), isFilled: true, isClosed: true);
                for (int i = 1; i <= segments; i++)
                {
                    double t = i / (double)segments;
                    double top = topY + Math.Sin(t * Math.PI * 3.0 + time * surface.Frequency + phase) * surface.Amplitude * 0.08;
                    context.LineTo(new Point(t * width, top), isStroked: true, isSmoothJoin: true);
                }
                for (int i = segments; i >= 0; i--)
                {
                    double t = i / (double)segments;
                    context.LineTo(new Point(t * width, AuroraBottom(t, height, time, surface, band)), isStroked: true, isSmoothJoin: true);
                }
            }
            geometry.Freeze();
            return geometry;
        }

        private static Point Perimeter(double distance, double width, double height, double inset)
        {
            double perimeter = 2 * (width + height);
            double d = distance % perimeter;
            if (d < 0) d += perimeter;
            if (d < width) return new Point(inset + d, inset);
            d -= width;
            if (d < height) return new Point(inset + width, inset + d);
            d -= height;
            if (d < width) return new Point(inset + width - d, inset + height);
            d -= width;
            return new Point(inset, inset + height - d);
        }

        private sealed class FrameResources
        {
            public LayerResources[] Layers { get; }
            public SurfaceResources[] Surfaces { get; }

            public FrameResources(FxRenderFrame frame)
            {
                Layers = frame.Layers.ToArray().Select(static layer => new LayerResources(layer)).ToArray();
                Surfaces = frame.Surfaces.ToArray().Select(surface => new SurfaceResources(surface, frame.RecipePalette)).ToArray();
            }
        }

        private void RecordMetrics(RenderMetrics metrics, long elapsedTicks, long allocatedBytes)
        {
            _renderCount++;
            _renderTicks += elapsedTicks;
            _renderAllocatedBytes += allocatedBytes;
            _drawOperations += metrics.DrawOperations;
            _particles += metrics.Particles;
            _trailSegments += metrics.TrailSegments;
            _linkChecks += metrics.LinkChecks;

            long now = Stopwatch.GetTimestamp();
            double seconds = (now - _metricsWindowStart) / (double)Stopwatch.Frequency;
            if (seconds < 5) return;
            double averageMs = _renderCount == 0 ? 0
                : _renderTicks * 1000.0 / Stopwatch.Frequency / _renderCount;
            Logger.Info($"FX RENDER METRICS: fps={_renderCount / seconds:0.0}, " +
                $"cpu={averageMs:0.00}ms/render, managed={_renderAllocatedBytes / seconds / 1024.0:0.0}KB/s, " +
                $"particles={_particles / (double)_renderCount:0.0}/render, " +
                $"trails={_trailSegments / (double)_renderCount:0.0}/render, " +
                $"linkChecks={_linkChecks / (double)_renderCount:0.0}/render, " +
                $"drawOps={_drawOperations / (double)_renderCount:0.0}/render.");
            _metricsWindowStart = now;
            _renderTicks = _renderAllocatedBytes = _drawOperations = _particles = _trailSegments = _linkChecks = 0;
            _renderCount = 0;
        }

        private struct RenderMetrics
        {
            public long DrawOperations;
            public long Particles;
            public long TrailSegments;
            public long LinkChecks;
        }

        private sealed class LayerResources
        {
            public Brush[] Colors { get; }
            public Brush[] Glows { get; }
            public Pen[] Pens { get; }
            public Geometry? Polygon { get; }
            public Dictionary<(char Character, int Color), FormattedText> Glyphs { get; } = new();
            public Typeface GlyphTypeface { get; } = new("Segoe UI");

            // Formas de la tienda v2 (solo se crean para la forma que usa la capa).
            public Brush[] Heads { get; }                       // tono casi blanco del color: cabeza de columna y reflejos
            public Brush[] BlobBrushes { get; } = Array.Empty<Brush>();
            public Geometry? PetalBody { get; }
            public Geometry? PetalVein { get; }
            public Pen[] PetalPens { get; } = Array.Empty<Pen>();
            public Geometry? LeafBody { get; }
            public Geometry? LeafVeins { get; }
            public Pen[] LeafPens { get; } = Array.Empty<Pen>();
            public Geometry? CrystalBody { get; }
            public Geometry? CrystalFacets { get; }
            public Pen[] CrystalPens { get; } = Array.Empty<Pen>();
            public Pen[] CrystalFacetPens { get; } = Array.Empty<Pen>();

            public LayerResources(FxRenderLayer layer)
            {
                string[] palette = layer.Palette.ToArray();
                if (palette.Length == 0) palette = new[] { "#FFFFFF" };
                Color[] parsed = palette.Select(ParseColor).ToArray();
                Colors = parsed.Select(CreateBrush).ToArray();
                Glows = parsed.Select(CreateGlow).ToArray();
                Pens = parsed.Select(color => CreatePen(color, layer.LineWidth)).ToArray();
                Heads = parsed.Select(color => CreateBrush(Mix(color, System.Windows.Media.Colors.White, 0.78))).ToArray();
                if (layer.Shape == FxShape.Poly) Polygon = CreatePolygon(layer.Sides);
                switch (layer.Shape)
                {
                    case FxShape.Petal:
                        PetalBody = CreatePetalBody();
                        PetalVein = CreatePetalVein();
                        PetalPens = parsed.Select(color => CreateUnitPen(Mix(color, System.Windows.Media.Colors.White, 0.6), 0.055, 150)).ToArray();
                        break;
                    case FxShape.Leaf:
                        LeafBody = CreateLeafBody();
                        LeafVeins = CreateLeafVeins();
                        LeafPens = parsed.Select(color => CreateUnitPen(Mix(color, System.Windows.Media.Colors.Black, 0.45), 0.07, 200)).ToArray();
                        break;
                    case FxShape.Crystal:
                        CrystalBody = CreateCrystalBody();
                        CrystalFacets = CreateCrystalFacets();
                        CrystalPens = parsed.Select(color => CreateUnitPen(Mix(color, System.Windows.Media.Colors.White, 0.5), 0.07, 235)).ToArray();
                        CrystalFacetPens = parsed.Select(color => CreateUnitPen(Mix(color, System.Windows.Media.Colors.White, 0.7), 0.045, 150)).ToArray();
                        break;
                    case FxShape.Blob:
                        BlobBrushes = parsed.Select(CreateBlobBrush).ToArray();
                        break;
                }
            }
        }

        private sealed class SurfaceResources
        {
            public Brush Sweep { get; }
            public Brush Glow { get; }
            public Pen Pen { get; }
            public Pen ThickPen { get; }
            public Brush AuroraBrush { get; }
            public Brush Vignette { get; }
            public Brush Flash { get; }
            public Pen RayPen { get; }

            public SurfaceResources(FxRenderSurface surface, ReadOnlyMemory<string> recipePalette)
            {
                string color = surface.Color;
                if (string.IsNullOrWhiteSpace(color))
                    color = recipePalette.Length > 0 ? recipePalette.Span[0] : "#FFFFFF";
                Color parsed = ParseColor(color);
                Sweep = CreateSweep(parsed);
                Glow = CreateGlow(parsed);
                Pen = CreatePen(parsed, surface.Width);
                ThickPen = CreatePen(parsed, surface.Width * 3);
                AuroraBrush = CreateAuroraBrush(parsed);
                Vignette = CreateVignetteBrush(parsed);
                Flash = CreateFlashBrush(parsed);
                RayPen = CreateRayPen(parsed);
            }
        }

        private static Color ParseColor(string value)
        {
            try { return (Color)ColorConverter.ConvertFromString(value)!; }
            catch { return Colors.White; }
        }

        private static Brush CreateBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Brush CreateGlow(Color color)
        {
            var brush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(220, color.R, color.G, color.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(110, color.R, color.G, color.B), 0.45));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
            brush.Freeze();
            return brush;
        }

        private static Brush CreateSweep(Color color)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0));
            brush.GradientStops.Add(new GradientStop(color, 0.5));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
            brush.Freeze();
            return brush;
        }

        private static Brush CreateAuroraBrush(Color color)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                MappingMode = BrushMappingMode.RelativeToBoundingBox
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(70, color.R, color.G, color.B), 0.22));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(120, color.R, color.G, color.B), 0.52));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(54, color.R, color.G, color.B), 0.84));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
            brush.Freeze();
            return brush;
        }

        private static Pen CreatePen(Color color, double width)
        {
            var pen = new Pen(CreateBrush(color), Math.Max(0.1, width))
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            pen.Freeze();
            return pen;
        }

        private static Color Mix(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            return Color.FromArgb(a.A,
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        private static Pen CreateUnitPen(Color color, double thickness, byte alpha)
        {
            var pen = new Pen(CreateBrush(Color.FromArgb(alpha, color.R, color.G, color.B)), thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            pen.Freeze();
            return pen;
        }

        private static Brush CreateBlobBrush(Color color)
        {
            // Cera: núcleo algo más claro, cuerpo sólido y borde que se funde con el fondo.
            var brush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.42, 0.38),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            Color core = Mix(color, System.Windows.Media.Colors.White, 0.28);
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, core.R, core.G, core.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(240, color.R, color.G, color.B), 0.55));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(150, color.R, color.G, color.B), 0.82));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
            brush.Freeze();
            return brush;
        }

        private static Brush CreateVignetteBrush(Color color)
        {
            var brush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.78,
                RadiusY = 0.78
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0.38));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(70, color.R, color.G, color.B), 0.72));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(190, color.R, color.G, color.B), 1));
            brush.Freeze();
            return brush;
        }

        private static Brush CreateFlashBrush(Color color)
        {
            // Luz del cielo: intensa arriba y apagándose hacia abajo.
            Color tint = Mix(color, System.Windows.Media.Colors.White, 0.55);
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(220, tint.R, tint.G, tint.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(90, tint.R, tint.G, tint.B), 0.55));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, tint.R, tint.G, tint.B), 1));
            brush.Freeze();
            return brush;
        }

        private static Pen CreateRayPen(Color color)
        {
            Color tint = Mix(color, System.Windows.Media.Colors.White, 0.35);
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, tint.R, tint.G, tint.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(210, tint.R, tint.G, tint.B), 0.32));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, tint.R, tint.G, tint.B), 1));
            brush.Freeze();
            var pen = new Pen(brush, 1.5) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
            pen.Freeze();
            return pen;
        }

        private static Geometry CreatePetalBody()
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext c = geometry.Open())
            {
                c.BeginFigure(new Point(0, -1), true, true);
                c.BezierTo(new Point(0.52, -0.45), new Point(0.50, 0.60), new Point(0, 1), true, true);
                c.BezierTo(new Point(-0.50, 0.60), new Point(-0.52, -0.45), new Point(0, -1), true, true);
            }
            geometry.Freeze();
            return geometry;
        }

        private static Geometry CreatePetalVein()
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext c = geometry.Open())
            {
                c.BeginFigure(new Point(0, -0.72), false, false);
                c.LineTo(new Point(0, 0.55), true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        private static Geometry CreateLeafBody()
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext c = geometry.Open())
            {
                c.BeginFigure(new Point(0, -1), true, true);
                c.BezierTo(new Point(0.78, -0.40), new Point(0.62, 0.58), new Point(0, 0.92), true, true);
                c.BezierTo(new Point(-0.62, 0.58), new Point(-0.78, -0.40), new Point(0, -1), true, true);
            }
            geometry.Freeze();
            return geometry;
        }

        /// <summary>Tallo + nervadura central + cuatro nervios laterales.</summary>
        private static Geometry CreateLeafVeins()
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext c = geometry.Open())
            {
                c.BeginFigure(new Point(0, -0.86), false, false);
                c.LineTo(new Point(0, 1.30), true, false);
                c.BeginFigure(new Point(0, -0.05), false, false); c.LineTo(new Point(0.42, -0.42), true, false);
                c.BeginFigure(new Point(0, -0.05), false, false); c.LineTo(new Point(-0.42, -0.42), true, false);
                c.BeginFigure(new Point(0, 0.40), false, false);  c.LineTo(new Point(0.36, 0.10), true, false);
                c.BeginFigure(new Point(0, 0.40), false, false);  c.LineTo(new Point(-0.36, 0.10), true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        private static Geometry CreateCrystalBody()
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext c = geometry.Open())
            {
                c.BeginFigure(new Point(0, -1), true, true);
                c.LineTo(new Point(0.52, -0.5), true, false);
                c.LineTo(new Point(0.52, 0.5), true, false);
                c.LineTo(new Point(0, 1), true, false);
                c.LineTo(new Point(-0.52, 0.5), true, false);
                c.LineTo(new Point(-0.52, -0.5), true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        private static Geometry CreateCrystalFacets()
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext c = geometry.Open())
            {
                c.BeginFigure(new Point(0, -1), false, false); c.LineTo(new Point(0, 1), true, false);
                c.BeginFigure(new Point(-0.52, -0.5), false, false);
                c.LineTo(new Point(0, 0), true, false);
                c.LineTo(new Point(0.52, -0.5), true, false);
                c.BeginFigure(new Point(-0.52, 0.5), false, false);
                c.LineTo(new Point(0, 0), true, false);
                c.LineTo(new Point(0.52, 0.5), true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        private static Geometry CreatePolygon(int sides)
        {
            sides = Math.Clamp(sides, 3, 12);
            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                for (int i = 0; i < sides; i++)
                {
                    double angle = Math.PI * 2 * i / sides;
                    var point = new Point(Math.Cos(angle), Math.Sin(angle));
                    if (i == 0) context.BeginFigure(point, true, true);
                    else context.LineTo(point, true, false);
                }
            }
            geometry.Freeze();
            return geometry;
        }
    }
}
