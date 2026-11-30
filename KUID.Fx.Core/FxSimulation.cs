using System;
using System.Collections.Generic;

namespace KUID.Services.Fx
{
    /// <summary>Estado de una partícula del motor nuevo. Todos los campos significan lo mismo en todos los efectos.</summary>
    public struct FxParticle
    {
        public double X, Y, VX, VY;
        public double Age, Life;
        public double Size, Alpha;      // Alpha = opacidad base (la curva se aplica al dibujar con <see cref="FxSimulation.AlphaAt"/>)
        public double Phase, Rot, Spin;
        public int Color;               // índice en la paleta de la capa
        public int GlyphSeed;
        public double[]? Trail;         // historial de posiciones (x0,y0,x1,y1…), la más reciente primero
        public int TrailN;
    }

    /// <summary>Capa en ejecución: su definición, su reserva de partículas y el acumulador de emisión.</summary>
    public sealed class FxLayerState
    {
        public FxLayer Def { get; }
        internal FxParticle[] P = new FxParticle[8];
        internal int N;
        internal double Acc;
        internal double BeatClock = -0.0001;   // reloj de latidos (BeatPeriod); arranca justo antes de 0 para que el primer «lub» salga al empezar
        internal double Boost;                 // segundos restantes de pulso acelerado tras un clic
        /// <summary>Colores efectivos (hex) de la capa: los suyos o, si no tiene, los de la receta.</summary>
        public IReadOnlyList<string> Palette { get; }

        public FxLayerState(FxLayer def, IReadOnlyList<string> palette)
        {
            Def = def;
            Palette = palette;
        }

        public int Count => N;
        public ReadOnlySpan<FxParticle> Particles => new ReadOnlySpan<FxParticle>(P, 0, N);
    }

    /// <summary>
    /// Simulación de una <see cref="FxRecipe"/>: emite, mueve y mata partículas según las reglas de cada capa. NO dibuja.
    /// Admite un puntero (para atraer / repeler y ráfagas al hacer clic). LÓGICA PURA (sin WPF) y determinista con semilla.
    /// </summary>
    public sealed class FxSimulation
    {
        private static readonly string[] DefaultPalette = { "#FFFFFF" };

        private readonly Random _rng;
        private readonly FxLayerState[] _layers;
        private double _w, _h;
        private double _speed = 1.0, _density = 1.0, _wind = 0.0;
        private double _cx = -1, _cy = -1;
        private bool _inside, _wasPressed;
        private bool _warmed;

        public FxRecipe Recipe { get; }
        public IReadOnlyList<FxLayerState> Layers => _layers;
        public double Time { get; private set; }
        public double Width => _w;
        public double Height => _h;
        public bool PointerInside => _inside;

        /// <summary>Clics (o eventos de la app) recibidos; los renderers lo usan para dibujar efectos puntuales, como el rayo de un clic.</summary>
        public int ClickCount { get; private set; }
        public double ClickTime { get; private set; } = -1000;
        public double ClickX { get; private set; }
        public double ClickY { get; private set; }
        public double PointerX => _cx;
        public double PointerY => _cy;

        public int Count
        {
            get { int n = 0; foreach (var l in _layers) n += l.N; return n; }
        }

        public double Speed
        {
            get => _speed;
            set => _speed = FxValueRules.ClampSpeed(value);
        }

        public double Wind
        {
            get => _wind;
            set => _wind = FxValueRules.ClampWind(value);
        }

        public double Density
        {
            get => _density;
            set
            {
                double v = FxValueRules.ClampDensity(value);
                if (v == _density) return;
                _density = v;
                for (int i = 0; i < _layers.Length; i++) Trim(_layers[i]);
            }
        }

        public FxSimulation(FxRecipe recipe, int? seed = null)
        {
            Recipe = recipe;
            _wind = FxValueRules.ClampWind(recipe.Wind);
            _rng = seed.HasValue ? new Random(seed.Value) : new Random();
            var list = new List<FxLayerState>();
            foreach (var def in recipe.Layers)
            {
                IReadOnlyList<string> pal = def.Colors.Count > 0 ? def.Colors
                                          : recipe.Colors.Count > 0 ? recipe.Colors
                                          : DefaultPalette;
                list.Add(new FxLayerState(def, pal));
            }
            _layers = list.ToArray();
        }

        public void Resize(double width, double height)
        {
            double w = double.IsNaN(width) || double.IsInfinity(width) ? 0 : Math.Max(0, width);
            double h = double.IsNaN(height) || double.IsInfinity(height) ? 0 : Math.Max(0, height);
            if (w == _w && h == _h) return;
            _w = w; _h = h;
            if (!_warmed && w > 8 && h > 8)
            {
                _warmed = true;
                Prewarm(Recipe.Warmup);
            }
        }

        /// <summary>Simula unos segundos de golpe para que el efecto no arranque vacío.</summary>
        public void Prewarm(double seconds)
        {
            double t = Math.Clamp(seconds, 0, 8);
            for (double s = 0; s < t; s += 0.1) Step(0.1);
        }

        /// <summary>Posición del puntero relativa al panel. <paramref name="pressed"/> = botón izquierdo (el flanco de subida dispara las ráfagas).</summary>
        public void SetPointer(double x, double y, bool inside, bool pressed = false)
        {
            if (double.IsNaN(x) || double.IsNaN(y)) return;
            _cx = x; _cy = y; _inside = inside;
            if (inside && pressed && !_wasPressed) BurstAt(x, y);
            _wasPressed = pressed;
        }

        public void PointerLeft() { _inside = false; _wasPressed = false; }

        /// <summary>Ráfaga en un punto (clic, o un evento de la app: abrir un acceso, soltar un icono…). Respeta BurstOnClick de cada capa.</summary>
        public void BurstAt(double x, double y, double multiplier = 1.0)
        {
            ClickCount++;
            ClickTime = Time; ClickX = x; ClickY = y;

            int burstColor = -1;   // un único color por explosión: todas las chispas (y su destello) comparten tono
            for (int li = 0; li < _layers.Length; li++)
            {
                var ls = _layers[li];
                var d = ls.Def;

                if (d.ClickKillRadius > 0) PopNear(li, x, y, d.ClickKillRadius);

                if (d.BeatPeriod > 0)
                {
                    if (d.BurstOnClick > 0) ls.Boost = 3.5;   // el corazón se acelera unos segundos
                    continue;
                }

                double n = d.BurstOnClick * multiplier * Math.Max(0.25, _density);
                int count = (int)Math.Round(n);
                if (count <= 0) continue;
                if (burstColor < 0) burstColor = _rng.Next(1 << 16);
                int color = ls.Palette.Count > 0 ? burstColor % ls.Palette.Count : 0;
                for (int i = 0; i < count && ls.N < FxRecipe.MaxPerLayer + 40; i++)
                    Add(ls, x, y, burst: true, color);
            }
        }

        /// <summary>Revienta las partículas de una capa cercanas a un punto (burbujas al hacer clic): disparan su muerte.</summary>
        private void PopNear(int li, double x, double y, double radius)
        {
            var ls = _layers[li];
            for (int i = 0; i < ls.N; i++)
            {
                ref FxParticle p = ref ls.P[i];
                double dx = p.X - x, dy = p.Y - y, r = radius + p.Size;
                if (dx * dx + dy * dy > r * r) continue;
                Die(li, in p);
                Kill(ls, i); i--;
            }
        }

        public void Step(double dtSeconds)
        {
            if (double.IsNaN(dtSeconds) || _w < 1 || _h < 1) return;
            double dt = Math.Clamp(dtSeconds, 0, 0.1);
            if (dt == 0) return;
            double s = dt * _speed;
            Time += s;

            for (int li = 0; li < _layers.Length; li++)
            {
                var ls = _layers[li];
                var d = ls.Def;
                Emit(ls, s);

                for (int i = 0; i < ls.N; i++)
                {
                    ref FxParticle p = ref ls.P[i];
                    p.Age += s;
                    if (p.Age >= p.Life) { Die(li, in p); Kill(ls, i); i--; continue; }

                    double ax = 0, ay = d.Gravity;

                    if (d.Swirl != 0 || d.CenterPull != 0)
                    {
                        double dx = p.X - _w * 0.5, dy = p.Y - _h * 0.5;
                        double r = Math.Sqrt(dx * dx + dy * dy) + 0.001;
                        ax += (-dy / r) * d.Swirl - (dx / r) * d.CenterPull;
                        ay += (dx / r) * d.Swirl - (dy / r) * d.CenterPull;
                    }

                    if (d.Buoyancy > 0)
                        ay += d.Buoyancy * Math.Sin(p.Age * (Math.PI * 2) / d.BuoyancyPeriod + p.Phase);

                    if (d.Turbulence > 0)
                    {
                        double sc = d.TurbulenceScale;
                        double a = (Math.Sin(p.X * sc + Time * 0.7 + p.Phase) + Math.Cos(p.Y * sc * 1.3 - Time * 0.5)) * Math.PI;
                        ax += Math.Cos(a) * d.Turbulence;
                        ay += Math.Sin(a) * d.Turbulence;
                    }

                    if (d.Curl > 0)
                    {
                        // A smooth, deterministic curl-like field gives smoke, leaves and energy
                        // streams a richer flow without storing a grid or allocating per particle.
                        double u = p.X * d.TurbulenceScale + Time * 0.43 + p.Phase;
                        double v = p.Y * d.TurbulenceScale * 1.27 - Time * 0.31 + p.Phase * 0.73;
                        ax += Math.Sin(u + Math.Cos(v)) * d.Curl;
                        ay += Math.Cos(v - Math.Sin(u)) * d.Curl;
                    }

                    if (d.Attract != 0 && _inside)
                    {
                        double dx = _cx - p.X, dy = _cy - p.Y;
                        double dist = Math.Sqrt(dx * dx + dy * dy) + 0.001;
                        if (dist < d.CursorRadius)
                        {
                            double f = (1 - dist / d.CursorRadius) * d.Attract;
                            ax += dx / dist * f;
                            ay += dy / dist * f;
                        }
                    }

                    p.VX += ax * s;
                    p.VY += ay * s;
                    if (d.Drag > 0)
                    {
                        double k = Math.Exp(-d.Drag * s);
                        p.VX *= k; p.VY *= k;
                    }
                    double sway = d.SwayAmplitude > 0
                        ? Math.Sin(p.Age * d.SwayFrequency * Math.PI * 2 + p.Phase) * d.SwayAmplitude
                        : 0;
                    p.X += (p.VX + _wind * 60 * d.WindResponse + sway) * s;
                    p.Y += p.VY * s;
                    p.Rot += p.Spin * s;

                    if (d.Trail > 0) PushTrail(ref p, d.Trail);

                    if (d.DeathAtApex && p.VY >= 0 && p.Age > 0.15) { Die(li, in p); Kill(ls, i); i--; continue; }
                    if (d.KillAtFloor && p.VY > 0)
                    {
                        // El «suelo» tiene profundidad: cada gota toca a una altura distinta (según su fase) y se ve más real.
                        double floor = _h - 2 - (p.Phase / (Math.PI * 2)) * _h * 0.14;
                        if (p.Y >= floor) { Die(li, in p); Kill(ls, i); i--; continue; }
                    }
                    if (d.KillAtCeiling && p.VY < 0)
                    {
                        double ceiling = 4 + (p.Phase / (Math.PI * 2)) * _h * 0.10;
                        if (p.Y <= ceiling) { Die(li, in p); Kill(ls, i); i--; continue; }
                    }
                    if (d.ShedLayer >= 0 && d.ShedRate > 0 && _rng.NextDouble() < d.ShedRate * s)
                        Shed(li, d.ShedLayer, in p);

                    // Bordes
                    double m = Math.Max(24, p.Size * 3);
                    if (d.TailLength > 0) m = Math.Max(m, d.TailLength * p.Size * 1.15);   // la cola de una columna sigue visible tras la cabeza
                    if (d.Wrap)
                    {
                        if (p.X < -m) p.X = _w + m; else if (p.X > _w + m) p.X = -m;
                        if (p.Y < -m) p.Y = _h + m; else if (p.Y > _h + m) p.Y = -m;
                        if (p.TrailN > 0) p.TrailN = 0;   // evita una estela que cruce todo el panel
                    }
                    else if (d.Bounce)
                    {
                        if (p.X < 0) { p.X = 0; p.VX = Math.Abs(p.VX); }
                        else if (p.X > _w) { p.X = _w; p.VX = -Math.Abs(p.VX); }
                        if (p.Y < 0) { p.Y = 0; p.VY = Math.Abs(p.VY); }
                        else if (p.Y > _h) { p.Y = _h; p.VY = -Math.Abs(p.VY); }
                    }
                    else if (p.X < -m * 2 || p.X > _w + m * 2 || p.Y < -m * 2 || p.Y > _h + m * 2)
                    {
                        Kill(ls, i); i--;
                    }
                }
            }
        }

        // ── Curvas (las usa también el dibujo) ───────────────────────────────

        /// <summary>Opacidad final (0‥1) de la partícula según la curva de su capa.</summary>
        public static double AlphaAt(FxLayer d, in FxParticle p)
        {
            double t = p.Life > 0 ? Math.Clamp(p.Age / p.Life, 0, 1) : 1;
            double fade = Math.Min(Math.Min(t / 0.2, 1.0), Math.Min((1 - t) / 0.3, 1.0));
            double k = d.AlphaCurve switch
            {
                FxAlphaCurve.Constant  => 1.0,
                FxAlphaCurve.FadeOut   => 1 - t,
                FxAlphaCurve.FadeInOut => fade,
                FxAlphaCurve.Flicker   => fade * (0.55 + 0.45 * Math.Sin(p.Age * 14 + p.Phase * 3)),
                FxAlphaCurve.Pulse     => fade * (0.5 + 0.5 * Math.Sin(p.Age * 2.4 + p.Phase)),
                _ => 1.0
            };
            return Math.Clamp(p.Alpha * k, 0, 1);
        }

        /// <summary>Factor de tamaño (0‥1.x) de la partícula según la curva de su capa.</summary>
        public static double SizeAt(FxLayer d, in FxParticle p)
        {
            double t = p.Life > 0 ? Math.Clamp(p.Age / p.Life, 0, 1) : 1;
            return d.SizeCurve switch
            {
                FxSizeCurve.Grow   => Math.Max(0.04, t),
                FxSizeCurve.Shrink => 1 - 0.85 * t,
                FxSizeCurve.Pulse  => 0.75 + 0.25 * Math.Sin(p.Age * 3 + p.Phase),
                _ => 1.0
            };
        }

        // ── Emisión ──────────────────────────────────────────────────────────

        private int Cap(FxLayerState ls) => (int)Math.Round(ls.Def.Max * _density);

        private void Trim(FxLayerState ls)
        {
            int cap = Cap(ls);
            if (ls.N > cap) ls.N = Math.Max(0, cap);
        }

        private void Emit(FxLayerState ls, double s)
        {
            var d = ls.Def;
            if (d.BeatPeriod > 0) { EmitBeat(ls, s); return; }
            if (d.Rate <= 0 || d.Max <= 0) return;
            if (d.Region == FxRegion.Cursor && !_inside) { ls.Acc = 0; return; }
            if (d.OnlyWhenHover && !_inside) { ls.Acc = 0; return; }

            double mult = _inside ? d.HoverBoost : 1.0;
            ls.Acc += d.Rate * _density * mult * s;
            int cap = Cap(ls);
            while (ls.Acc >= 1)
            {
                ls.Acc -= 1;
                if (ls.N >= cap) { ls.Acc = Math.Min(ls.Acc, 1); break; }
                Add(ls, double.NaN, double.NaN, burst: false);
            }
        }

        private void Add(FxLayerState ls, double ox, double oy, bool burst, int color = -1)
        {
            if (ls.N >= ls.P.Length)
            {
                int grow = Math.Min(Math.Max(ls.P.Length * 2, 8), FxRecipe.MaxPerLayer + 48);
                if (grow <= ls.P.Length) return;
                Array.Resize(ref ls.P, grow);
            }
            ref FxParticle p = ref ls.P[ls.N++];
            Spawn(ls.Def, ls.Palette.Count, ref p, ox, oy, burst, color);
        }

        // ── Latidos, muerte y chispas ────────────────────────────────────────

        /// <summary>Emite el «lub-dub»: un latido al empezar cada periodo y un segundo, más suave, tras BeatGap·periodo.</summary>
        private void EmitBeat(FxLayerState ls, double s)
        {
            var d = ls.Def;
            if (d.Max <= 0) return;
            if (ls.Boost > 0) ls.Boost = Math.Max(0, ls.Boost - s);
            double prev = ls.BeatClock;
            ls.BeatClock += s * (ls.Boost > 0 ? 1.7 : 1.0);
            CrossBeat(ls, prev, ls.BeatClock, 0.0, 1.0);
            if (d.BeatGap > 0) CrossBeat(ls, prev, ls.BeatClock, d.BeatGap, 0.8);
        }

        private void CrossBeat(FxLayerState ls, double prev, double now, double fraction, double strength)
        {
            double period = ls.Def.BeatPeriod;
            int a = (int)Math.Floor(prev / period - fraction);
            int b = (int)Math.Floor(now / period - fraction);
            for (int n = a + 1; n <= b; n++)
            {
                if (ls.N >= Cap(ls)) return;
                int before = ls.N;
                Add(ls, double.NaN, double.NaN, burst: false);
                if (ls.N > before && strength < 1.0)
                {
                    ref FxParticle p = ref ls.P[ls.N - 1];
                    p.Size *= 0.78 + 0.22 * strength;
                    p.Alpha *= strength;
                }
            }
        }

        /// <summary>Una partícula muere (por edad, apogeo, suelo o clic): puede dejar tras de sí partículas en otras capas.</summary>
        private void Die(int li, in FxParticle p)
        {
            var d = _layers[li].Def;
            if (d.DeathCount > 0) SpawnChildren(li, d.DeathLayer, d.DeathCount, in p);
            if (d.DeathCount2 > 0) SpawnChildren(li, d.DeathLayer2, d.DeathCount2, in p);
        }

        private void SpawnChildren(int self, int target, int count, in FxParticle p)
        {
            if (target < 0 || target >= _layers.Length || target == self) return;
            var child = _layers[target];
            int limit = Cap(child) + 40;
            int palette = child.Palette.Count;
            int color = palette > 0 ? p.Color % palette : 0;   // la explosión hereda el color del cohete
            for (int i = 0; i < count && child.N < limit; i++)
                Add(child, p.X, p.Y, burst: true, color);
        }

        private void Shed(int self, int target, in FxParticle p)
        {
            if (target < 0 || target >= _layers.Length || target == self) return;
            var child = _layers[target];
            if (child.N >= Cap(child) + 40) return;
            Add(child, p.X, p.Y, burst: false, p.Color % Math.Max(1, child.Palette.Count));
        }

        private void Kill(FxLayerState ls, int i)
        {
            ls.P[i] = ls.P[ls.N - 1];
            ls.N--;
        }

        private double R(double a, double b) => a + _rng.NextDouble() * (b - a);

        private void Spawn(FxLayer d, int paletteCount, ref FxParticle p, double ox, double oy, bool burst, int color = -1)
        {
            double size = R(d.SizeMin, d.SizeMax);
            double x, y;

            if (!double.IsNaN(ox)) { x = ox; y = oy; }
            else
            {
                switch (d.Region)
                {
                    case FxRegion.Top:    x = R(0, _w); y = -size; break;
                    case FxRegion.Bottom: x = R(0, _w); y = _h + size; break;
                    case FxRegion.Left:   x = -size; y = R(0, _h); break;
                    case FxRegion.Right:  x = _w + size; y = R(0, _h); break;
                    case FxRegion.Center: x = _w * 0.5 + R(-6, 6); y = _h * 0.5 + R(-6, 6); break;
                    case FxRegion.Cursor: x = _cx + R(-4, 4); y = _cy + R(-4, 4); break;
                    case FxRegion.Edges:
                    {
                        double per = 2 * (_w + _h);
                        double t = R(0, per);
                        if (t < _w) { x = t; y = 0; }
                        else if (t < _w + _h) { x = _w; y = t - _w; }
                        else if (t < 2 * _w + _h) { x = t - _w - _h; y = _h; }
                        else { x = 0; y = t - 2 * _w - _h; }
                        break;
                    }
                    default: x = R(0, _w); y = R(0, _h); break;
                }
                // Columnas (Matrix): la X se pega al centro de la columna para que los caracteres queden alineados.
                if (d.GridSnapX > 0) x = Math.Floor(x / d.GridSnapX) * d.GridSnapX + d.GridSnapX * 0.5;
            }

            double angle;
            if (d.Inward) angle = Math.Atan2(_h * 0.5 - y, _w * 0.5 - x) + R(-d.Spread, d.Spread) * 0.5 * Math.PI / 180.0;
            else angle = (d.Angle + R(-d.Spread * 0.5, d.Spread * 0.5)) * Math.PI / 180.0;
            double speed = R(d.SpeedMin, d.SpeedMax) * (burst ? 1.4 : 1.0);
            if (d.ApexMax > 0 && d.Gravity > 0)
            {
                // Lanzamiento balístico: la velocidad se calcula para que el apogeo sea una fracción de la altura del panel,
                // así el cohete explota dentro del panel sea cual sea su tamaño (v² = 2·g·h).
                double rise = R(d.ApexMin, d.ApexMax) * _h;
                rise = Math.Min(rise, Math.Max(10, y - 12));
                speed = Math.Sqrt(2 * d.Gravity * Math.Max(rise, 1));
            }

            p = new FxParticle
            {
                X = x, Y = y,
                VX = Math.Cos(angle) * speed,
                VY = Math.Sin(angle) * speed,
                Age = 0,
                Life = R(d.LifeMin, d.LifeMax),
                Size = size,
                Alpha = R(d.AlphaMin, d.AlphaMax),
                Phase = R(0, Math.PI * 2),
                Rot = R(0, 360),
                Spin = d.Spin * R(0.5, 1.5) * (_rng.Next(2) == 0 ? -1 : 1),
                Color = color >= 0 && paletteCount > 0 ? color % paletteCount : (paletteCount > 0 ? _rng.Next(paletteCount) : 0),
                GlyphSeed = _rng.Next(1 << 16),
                Trail = null,
                TrailN = 0
            };
        }

        private static void PushTrail(ref FxParticle p, int max)
        {
            p.Trail ??= new double[max * 2];
            if (p.Trail.Length < max * 2) Array.Resize(ref p.Trail, max * 2);
            if (p.TrailN > 0)
            {
                double dx = p.X - p.Trail[0], dy = p.Y - p.Trail[1];
                if (dx * dx + dy * dy < 6.0) return;   // no apilar puntos casi idénticos
            }
            int keep = Math.Min(p.TrailN, max - 1);
            if (keep > 0) Array.Copy(p.Trail, 0, p.Trail, 2, keep * 2);
            p.Trail[0] = p.X; p.Trail[1] = p.Y;
            p.TrailN = keep + 1;
        }
    }
}
