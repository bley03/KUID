using System;
using System.Collections.Generic;

namespace KUID.Services
{
    /// <summary>Una partícula lista para dibujar (coordenadas en píxeles, rotación en radianes).</summary>
    public struct FxSprite
    {
        public double X, Y, Size, Rotation, Alpha, Stretch;
        public byte R, G, B;
        public FxShape Shape;
        public bool Tail;
        public double Halo, HaloAlpha, Aspect;
    }

    public readonly record struct FxPoint(double X, double Y);

    /// <summary>Una cortina de aurora lista para dibujar (alturas en píxeles). <see cref="Tone"/> 0, 1, 2… decide su color.</summary>
    public struct FxCurtain
    {
        public double BaseY, Height, Amplitude, Phase, Alpha;
        public FxColor Color;
        public int Tone;     // posición dentro de su capa: con un solo color, las impares usan el matiz girado
        public int Index;    // número global de cortina: siembra el reparto de los rayos
        public bool Rays;
    }

    /// <summary>Un rayo activo: tronco, ramas y su edad. Se desvanece solo (ver <see cref="Alpha"/>).</summary>
    public sealed class FxBolt
    {
        internal FxBolt(FxPoint[] main, List<FxPoint[]> branches, double life, double width, FxColor color, double flashPeak)
        {
            Main = main; Branches = branches; Life = life; Width = width; Color = color; FlashPeak = flashPeak;
        }

        public FxPoint[] Main { get; }
        public IReadOnlyList<FxPoint[]> Branches { get; }
        public double Life { get; }
        public double Width { get; }
        public FxColor Color { get; }
        public double FlashPeak { get; }
        public double Age { get; internal set; }

        /// <summary>Opacidad del rayo: 1 al nacer, 0 al terminar su vida.</summary>
        public double Alpha => Life <= 0 ? 0 : Math.Pow(Math.Max(0, 1 - Age / Life), 1.5);
        internal double FlashAlpha => Life <= 0 ? 0 : FlashPeak * Math.Pow(Math.Max(0, 1 - Age / Life), 2);
    }

    /// <summary>
    /// Simulación del motor v2. LÓGICA PURA (sin WPF): produce sprites y rayos en píxeles; el renderizador solo los dibuja.
    /// Orden de dibujo: destello (<see cref="FlashAlpha"/>) → sprites (en orden de capas) → rayos.
    /// Determinista si se da una semilla. Coste acotado por el tope de partículas del efecto.
    /// </summary>
    public sealed class FxSimulator
    {
        public const double MaxStep = 0.1;
        private const double SubStep = 0.05;
        private const double Margin = 60;        // fuera de la pantalla, las partículas siguen vivas hasta pasar este margen
        private const double SpawnInset = 10;    // los emisores de borde nacen justo fuera del borde
        private const int MaxBoltsAlive = 3;
        private const double ReferenceArea = 500.0 * 400.0;   // panel de referencia del modo «población»

        private struct Particle
        {
            public double X, Y, VX, VY, Age, Life, Size0, Alpha0, Rot, Spin, Phase, PulseRate;
            public FxColor C0, C1;
        }

        private sealed class ParticleState
        {
            public ParticleState(FxParticleLayer layer) { Layer = layer; Items = new Particle[layer.Max]; }
            public readonly FxParticleLayer Layer;
            public readonly Particle[] Items;
            public int Count;
            public double Accumulator;
        }

        private sealed class CurtainState
        {
            public CurtainState(FxCurtainLayer layer, Random rng)
            {
                Layer = layer;
                int n = layer.Count;
                BaseYFrac = new double[n]; HeightFrac = new double[n]; Amp = new double[n];
                Speed = new double[n]; AlphaValue = new double[n]; Phase = new double[n];
                for (int i = 0; i < n; i++)
                {
                    BaseYFrac[i] = layer.BaseY.Lerp(rng.NextDouble());
                    HeightFrac[i] = layer.Height.Lerp(rng.NextDouble());
                    Amp[i] = layer.Amplitude.Lerp(rng.NextDouble());
                    Speed[i] = layer.WaveSpeed.Lerp(rng.NextDouble()) * (rng.NextDouble() < 0.5 ? -1 : 1);
                    AlphaValue[i] = layer.Alpha.Lerp(rng.NextDouble());
                    Phase[i] = rng.NextDouble() * 2 * Math.PI;
                }
            }

            public readonly FxCurtainLayer Layer;
            public readonly double[] BaseYFrac, HeightFrac, Amp, Speed, AlphaValue, Phase;
        }

        private sealed class BoltState
        {
            public BoltState(FxBoltLayer layer) { Layer = layer; }
            public readonly FxBoltLayer Layer;
            public double Timer;
        }

        private readonly Random _rng;
        private readonly List<ParticleState> _particleLayers = new List<ParticleState>();
        private readonly List<BoltState> _boltLayers = new List<BoltState>();
        private readonly List<CurtainState> _curtainLayers = new List<CurtainState>();
        private readonly FxCurtain[] _curtains;
        private int _curtainCount;
        private readonly List<FxBolt> _bolts = new List<FxBolt>();
        private readonly FxSprite[] _sprites;
        private int _spriteCount;
        private double _w, _h;
        private double _speed = 1.0, _density = 1.0, _windBias;
        private bool _prewarmed;
        private FxColor _flashColor = FxColor.White;
        private double _flashAlpha;

        public FxSimulator(FxDefinition definition, int? seed = null)
        {
            Definition = definition;
            _rng = seed.HasValue ? new Random(seed.Value) : new Random();
            int capacity = 0, curtainCapacity = 0;
            foreach (FxLayer layer in definition.Layers)
            {
                if (layer is FxParticleLayer p) { _particleLayers.Add(new ParticleState(p)); capacity += p.Max; }
                else if (layer is FxBoltLayer b) _boltLayers.Add(new BoltState(b) { Timer = b.Interval.Lerp(_rng.NextDouble()) });
                else if (layer is FxCurtainLayer c) { _curtainLayers.Add(new CurtainState(c, _rng)); curtainCapacity += c.Count; }
            }
            _sprites = new FxSprite[capacity];
            _curtains = new FxCurtain[curtainCapacity];
        }

        public FxDefinition Definition { get; }
        public double Width => _w;
        public double Height => _h;

        /// <summary>Multiplica el paso del tiempo del efecto (0,1 – 4).</summary>
        public double Speed { get => _speed; set => _speed = AnimationThemes.ClampSpeed(value); }

        /// <summary>Multiplica el ritmo de emisión y la frecuencia de rayos (0 = no emite nada nuevo).</summary>
        public double Density { get => _density; set => _density = AnimationThemes.ClampDensity(value); }

        /// <summary>Viento del usuario (−1 … 1): se suma al viento propio de cada capa de partículas.</summary>
        public double WindBias
        {
            get => _windBias;
            set => _windBias = double.IsNaN(value) ? 0 : Math.Clamp(value, -1.0, 1.0);
        }

        public int ParticleCount { get { int n = 0; foreach (ParticleState s in _particleLayers) n += s.Count; return n; } }
        public ReadOnlySpan<FxCurtain> Curtains => new ReadOnlySpan<FxCurtain>(_curtains, 0, _curtainCount);
        public ReadOnlySpan<FxSprite> Sprites => new ReadOnlySpan<FxSprite>(_sprites, 0, _spriteCount);
        public IReadOnlyList<FxBolt> Bolts => _bolts;
        public double FlashAlpha => _flashAlpha;
        public FxColor FlashColor => _flashColor;

        public void Resize(double width, double height)
        {
            _w = double.IsNaN(width) || double.IsInfinity(width) ? 0 : Math.Max(0, width);
            _h = double.IsNaN(height) || double.IsInfinity(height) ? 0 : Math.Max(0, height);

            if (!_prewarmed && _w >= 8 && _h >= 8)
            {
                _prewarmed = true;   // «precalentar»: que el efecto ya esté poblado al aparecer (niebla, humo…)
                foreach (ParticleState s in _particleLayers)
                {
                    if (s.Layer.Count > 0) AdvanceParticles(s, 0.0);   // modo población: se llena de golpe
                    else for (double t = 0; t < s.Layer.Prewarm; t += SubStep) AdvanceParticles(s, SubStep);
                }
                BuildSprites();
            }
        }

        public void Step(double dtSeconds)
        {
            if (double.IsNaN(dtSeconds) || double.IsInfinity(dtSeconds) || dtSeconds <= 0) return;
            if (_w < 8 || _h < 8) return;

            double sim = Math.Min(dtSeconds, MaxStep) * _speed;
            int n = Math.Max(1, (int)Math.Ceiling(sim / SubStep));
            double h = sim / n;
            for (int i = 0; i < n; i++) Advance(h);
            BuildSprites();
        }

        // ── Avance ─────────────────────────────────────────────────────────────
        private void Advance(double h)
        {
            foreach (ParticleState s in _particleLayers) AdvanceParticles(s, h);
            foreach (BoltState s in _boltLayers) AdvanceBolts(s, h);
            foreach (CurtainState s in _curtainLayers)
                for (int i = 0; i < s.Phase.Length; i++) s.Phase[i] += s.Speed[i] * h;

            for (int i = _bolts.Count - 1; i >= 0; i--)
            {
                _bolts[i].Age += h;
                if (_bolts[i].Age >= _bolts[i].Life) _bolts.RemoveAt(i);
            }
        }

        private void AdvanceParticles(ParticleState s, double h)
        {
            FxParticleLayer L = s.Layer;
            Particle[] items = s.Items;

            int deaths = 0;
            for (int i = s.Count - 1; i >= 0; i--)
            {
                ref Particle p = ref items[i];
                p.Age += h;
                bool dead = p.Age >= p.Life;

                if (!dead)
                {
                    if (L.Drag > 0) { double f = Math.Exp(-L.Drag * h); p.VX *= f; p.VY *= f; }
                    p.VX += L.Wind * h;
                    p.VY += L.Gravity * h;
                    p.X += (p.VX + _windBias * L.WindInfluence) * h;   // el viento del usuario desplaza sin acelerar (como el motor antiguo)
                    p.Y += p.VY * h;
                    if (L.Turbulence > 0) p.X += Math.Sin(p.Age * 2 * Math.PI * L.TurbulenceFreq + p.Phase) * L.Turbulence * h;
                    p.Rot += p.Spin * h;

                    double m = Math.Max(Margin, p.Size0);   // las partículas grandes (niebla) salen del todo antes de reaparecer
                    if (L.Wrap)
                    {
                        p.X = Wrap(p.X, -m, _w + m);
                        p.Y = Wrap(p.Y, -m, _h + m);
                    }
                    else if (p.X < -m || p.X > _w + m || p.Y < -m || p.Y > _h + m) dead = true;
                }

                if (dead) { items[i] = items[s.Count - 1]; s.Count--; deaths++; }
            }

            if (L.Count > 0)
            {
                // Modo población: se mantiene el número objetivo. Lo que muere se repone por el borde del emisor; lo que falta
                // por otra causa (primera vez, panel más grande, más densidad) aparece repartido por todo el panel.
                int target = PopulationTarget(L);
                if (s.Count > target) s.Count = target;
                int need = target - s.Count;
                int respawns = Math.Min(deaths, need);
                for (int i = 0; i < need; i++) Spawn(s, initial: i >= respawns);
                s.Accumulator = 0;
                return;
            }

            double rate = L.Rate * _density;
            if (rate <= 0) { s.Accumulator = 0; return; }
            s.Accumulator += rate * h;
            while (s.Accumulator >= 1)
            {
                s.Accumulator -= 1;
                if (s.Count < items.Length) Spawn(s);
            }
        }

        private int PopulationTarget(FxParticleLayer L)
        {
            if (_density <= 0) return 0;
            double area = Math.Clamp(_w * _h / ReferenceArea, 0.1, 4.0);
            return Math.Clamp((int)Math.Round(L.Count * area * _density), 1, L.Max);
        }

        private static double Wrap(double v, double min, double max)
        {
            double span = max - min;
            if (span <= 0) return min;
            double r = (v - min) % span;
            if (r < 0) r += span;
            return min + r;
        }

        private void Spawn(ParticleState s, bool initial = false)
        {
            FxParticleLayer L = s.Layer;
            double x, y;
            switch (initial ? FxEmitter.Area : L.Emitter)
            {
                case FxEmitter.Top:    x = _rng.NextDouble() * _w; y = -SpawnInset; break;
                case FxEmitter.Bottom: x = _rng.NextDouble() * _w; y = _h + SpawnInset; break;
                case FxEmitter.Left:   x = -SpawnInset; y = _rng.NextDouble() * _h; break;
                case FxEmitter.Right:  x = _w + SpawnInset; y = _rng.NextDouble() * _h; break;
                case FxEmitter.Point:
                {
                    double r = L.EmitRadius * Math.Sqrt(_rng.NextDouble());
                    double a = _rng.NextDouble() * 2 * Math.PI;
                    x = L.EmitX * _w + Math.Cos(a) * r;
                    y = L.EmitY * _h + Math.Sin(a) * r;
                    break;
                }
                default: x = _rng.NextDouble() * _w; y = _rng.NextDouble() * _h; break;
            }

            double angle = L.Angle.Lerp(_rng.NextDouble()) * Math.PI / 180.0;   // 0° = derecha, 90° = abajo
            double speed = L.Speed.Lerp(_rng.NextDouble());

            ref Particle p = ref s.Items[s.Count++];
            p.X = x; p.Y = y;
            p.VX = Math.Cos(angle) * speed;
            p.VY = Math.Sin(angle) * speed;
            p.Age = 0;
            p.Life = L.Life.Lerp(_rng.NextDouble());
            p.Size0 = L.SizeFrac.Max > 0
                ? Math.Clamp(_w * L.SizeFrac.Lerp(_rng.NextDouble()), L.Size.Min, L.Size.Max)
                : L.Size.Lerp(_rng.NextDouble());
            p.Alpha0 = L.Alpha.Lerp(_rng.NextDouble());
            p.Spin = L.Spin.Lerp(_rng.NextDouble()) * Math.PI / 180.0;
            p.Rot = L.AlignToVelocity ? 0 : _rng.NextDouble() * 2 * Math.PI;
            p.Phase = _rng.NextDouble() * 2 * Math.PI;
            p.PulseRate = L.Pulse.Max > 0 ? L.Pulse.Lerp(_rng.NextDouble()) : 0;   // sin parpadeo no se gasta ni un número aleatorio
            p.C0 = L.Colors[_rng.Next(L.Colors.Count)];
            p.C1 = L.ColorTo ?? p.C0;
            if (initial) p.Age = _rng.NextDouble() * p.Life;   // el relleno inicial no muere todo a la vez
        }

        // ── Rayos ──────────────────────────────────────────────────────────────
        private void AdvanceBolts(BoltState s, double h)
        {
            if (_density <= 0) return;
            s.Timer -= h * Math.Max(0.1, _density);
            if (s.Timer > 0) return;

            FxBoltLayer L = s.Layer;
            s.Timer = L.Interval.Lerp(_rng.NextDouble());
            if (_bolts.Count >= MaxBoltsAlive) return;

            double sx = L.OriginX.Lerp(_rng.NextDouble()) * _w;
            double ex = Math.Clamp(sx + (_rng.NextDouble() * 2 - 1) * L.Drift * _w, 0, _w);
            double ey = L.Reach.Lerp(_rng.NextDouble()) * _h;

            FxPoint[] main = BuildPath(sx, 0, ex, ey, L.Segments, L.Jitter);
            var branches = new List<FxPoint[]>();
            double length = Math.Sqrt((ex - sx) * (ex - sx) + ey * ey);
            double heading = Math.Atan2(ey, ex - sx);

            for (int i = 1; i < main.Length - 1 && branches.Count < L.MaxBranches; i++)
            {
                if (_rng.NextDouble() >= L.BranchChance) continue;
                double dir = heading + (_rng.Next(2) == 0 ? -1 : 1) * (0.35 + _rng.NextDouble() * 0.55);
                double len = length * (0.12 + _rng.NextDouble() * 0.2);
                FxPoint from = main[i];
                branches.Add(BuildPath(from.X, from.Y, from.X + Math.Cos(dir) * len, from.Y + Math.Sin(dir) * len, 4, L.Jitter));
            }

            _bolts.Add(new FxBolt(main, branches, L.Life.Lerp(_rng.NextDouble()), L.Width, L.Color, L.Flash));
        }

        private FxPoint[] BuildPath(double sx, double sy, double ex, double ey, int segments, double jitter)
        {
            double dx = ex - sx, dy = ey - sy;
            double len = Math.Sqrt(dx * dx + dy * dy);
            double nx = len > 1e-9 ? -dy / len : 0, ny = len > 1e-9 ? dx / len : 0;   // perpendicular unitaria
            double amp = jitter * len * 0.5;

            var points = new FxPoint[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                double t = (double)i / segments;
                double off = (i == 0 || i == segments) ? 0 : (_rng.NextDouble() * 2 - 1) * amp;
                points[i] = new FxPoint(sx + dx * t + nx * off, sy + dy * t + ny * off);
            }
            return points;
        }

        // ── Salida ─────────────────────────────────────────────────────────────
        private void BuildSprites()
        {
            int k = 0;
            foreach (ParticleState s in _particleLayers)
            {
                FxParticleLayer L = s.Layer;
                for (int i = 0; i < s.Count; i++)
                {
                    ref Particle p = ref s.Items[i];
                    double t = p.Life > 0 ? Math.Min(1.0, p.Age / p.Life) : 1.0;
                    double alpha = p.Alpha0 * L.AlphaOverLife.Eval(t);
                    if (p.PulseRate > 0)   // parpadeo: el brillo oscila entre (1 − profundidad) y 1
                        alpha *= 1.0 - L.PulseDepth * (0.5 - 0.5 * Math.Sin(2 * Math.PI * p.PulseRate * p.Age + p.Phase));
                    alpha = Math.Clamp(alpha, 0, 1);
                    double size = p.Size0 * L.SizeOverLife.Eval(t);
                    if (alpha < 0.002 || size < 0.05) continue;   // invisibles: no se dibujan

                    ref FxSprite sp = ref _sprites[k++];
                    sp.X = p.X; sp.Y = p.Y; sp.Size = size; sp.Alpha = alpha;
                    sp.Rotation = L.AlignToVelocity
                        ? Math.Atan2(p.VY, p.VX)
                        : p.Rot + (L.Swing > 0 ? L.Swing * Math.PI / 180.0 * Math.Sin(2 * Math.PI * L.TurbulenceFreq * p.Age + p.Phase) : 0);
                    sp.Stretch = L.Stretch;
                    sp.Tail = L.Tail;
                    sp.Halo = L.Halo; sp.HaloAlpha = L.HaloAlpha; sp.Aspect = L.Aspect;
                    sp.Shape = L.Shape;
                    sp.R = Mix(p.C0.R, p.C1.R, t);
                    sp.G = Mix(p.C0.G, p.C1.G, t);
                    sp.B = Mix(p.C0.B, p.C1.B, t);
                }
            }
            _spriteCount = k;

            BuildCurtains();

            double flash = 0;
            foreach (FxBolt b in _bolts)
            {
                double f = b.FlashAlpha;
                if (f > flash) { flash = f; _flashColor = b.Color; }
            }
            _flashAlpha = Math.Clamp(flash, 0, 1);
        }

        /// <summary>Cuántas cortinas de una capa se ven con la densidad actual (0 = ninguna; nunca más que las definidas).</summary>
        private int VisibleCurtains(int count) =>
            _density <= 0 ? 0 : Math.Min(count, Math.Max(1, (int)Math.Round(count * _density)));

        private void BuildCurtains()
        {
            int k = 0, index = 0;
            foreach (CurtainState s in _curtainLayers)
            {
                FxCurtainLayer L = s.Layer;
                int visible = VisibleCurtains(L.Count);
                for (int i = 0; i < visible; i++)
                {
                    ref FxCurtain c = ref _curtains[k++];
                    c.BaseY = s.BaseYFrac[i] * _h;
                    c.Height = s.HeightFrac[i] * _h;
                    c.Amplitude = s.Amp[i];
                    c.Phase = s.Phase[i];
                    c.Alpha = s.AlphaValue[i];
                    c.Tone = i;
                    c.Index = index++;
                    c.Rays = L.Rays;
                    c.Color = L.Colors.Count >= 2 ? L.Colors[i % L.Colors.Count]
                            : (i % 2 == 0 ? L.Colors[0] : L.Colors[0].RotateHue(55));
                }
            }
            _curtainCount = k;
        }

        private static byte Mix(byte a, byte b, double t) => (byte)Math.Clamp(Math.Round(a + (b - a) * t), 0, 255);
    }
}
