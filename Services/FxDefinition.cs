using System;
using System.Collections.Generic;
using System.Linq;

namespace KUID.Services
{
    /// <summary>Forma con la que el renderizador dibuja cada partícula.</summary>
    public enum FxShape { Circle, Glow, Streak, Square, Star, Petal, Ring, Bubble }

    /// <summary>De dónde nacen las partículas.</summary>
    public enum FxEmitter { Area, Top, Bottom, Left, Right, Point }

    public readonly record struct FxColor(byte R, byte G, byte B)
    {
        public static FxColor White => new FxColor(255, 255, 255);

        public static bool TryParse(string? hex, out FxColor color)
        {
            color = White;
            string n = AnimationThemes.NormalizeColor(hex);
            if (n.Length != 7) return false;
            color = new FxColor(Convert.ToByte(n.Substring(1, 2), 16), Convert.ToByte(n.Substring(3, 2), 16), Convert.ToByte(n.Substring(5, 2), 16));
            return true;
        }

        /// <summary>Gira el matiz (en grados) manteniendo saturación y brillo. Sirve para sacar un segundo tono de un color.</summary>
        public FxColor RotateHue(double degrees)
        {
            double r = R / 255.0, g = G / 255.0, b = B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double d = max - min, h = 0;
            if (d > 1e-9)
            {
                if (max == r) h = 60 * (((g - b) / d) % 6);
                else if (max == g) h = 60 * ((b - r) / d + 2);
                else h = 60 * ((r - g) / d + 4);
            }
            if (h < 0) h += 360;
            double s = max <= 0 ? 0 : d / max, v = max;
            h = (h + degrees) % 360;
            if (h < 0) h += 360;

            double cc = v * s, x = cc * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - cc;
            double rr, gg, bb;
            if (h < 60) { rr = cc; gg = x; bb = 0; }
            else if (h < 120) { rr = x; gg = cc; bb = 0; }
            else if (h < 180) { rr = 0; gg = cc; bb = x; }
            else if (h < 240) { rr = 0; gg = x; bb = cc; }
            else if (h < 300) { rr = x; gg = 0; bb = cc; }
            else { rr = cc; gg = 0; bb = x; }
            return new FxColor((byte)Math.Round((rr + m) * 255), (byte)Math.Round((gg + m) * 255), (byte)Math.Round((bb + m) * 255));
        }
    }

    /// <summary>Intervalo [Min, Max]; cada partícula elige un valor al azar dentro de él.</summary>
    public readonly record struct FxRange(double Min, double Max)
    {
        public double Lerp(double t) => Min + (Max - Min) * t;
    }

    /// <summary>Curva lineal por tramos sobre la vida de la partícula (t de 0 a 1).</summary>
    public sealed class FxCurve
    {
        private readonly double[] _t;
        private readonly double[] _v;

        public FxCurve(IEnumerable<(double T, double V)> points)
        {
            var list = points.OrderBy(p => p.T).ToList();
            if (list.Count == 0) list.Add((0.0, 1.0));
            _t = list.Select(p => p.T).ToArray();
            _v = list.Select(p => p.V).ToArray();
        }

        public static FxCurve Constant(double value) => new FxCurve(new[] { (0.0, value) });

        public int Count => _t.Length;
        public IEnumerable<(double T, double V)> Points => _t.Zip(_v, (t, v) => (t, v));

        public double Eval(double t)
        {
            int last = _t.Length - 1;
            if (last == 0 || t <= _t[0]) return _v[0];
            if (t >= _t[last]) return _v[last];
            for (int i = 1; i <= last; i++)
            {
                if (t > _t[i]) continue;
                double span = _t[i] - _t[i - 1];
                if (span <= 1e-9) return _v[i];
                double f = (t - _t[i - 1]) / span;
                return _v[i - 1] + (_v[i] - _v[i - 1]) * f;
            }
            return _v[last];
        }
    }

    public abstract record FxLayer;

    /// <summary>Capa de partículas: un emisor con física sencilla y curvas de tamaño / transparencia / color.</summary>
    public sealed record FxParticleLayer : FxLayer
    {
        public int Max { get; init; } = 100;
        public double Rate { get; init; } = 30;
        public double Prewarm { get; init; }

        /// <summary>
        /// Modo «población»: partículas simultáneas con densidad 1 en un panel de referencia de 500×400 (se escala con el área del
        /// panel y con la densidad del usuario). Se mantienen constantes —al morir una nace otra— y al empezar ya está todo lleno.
        /// Si vale 0 se usa <see cref="Rate"/> (modo «goteo»).
        /// </summary>
        public double Count { get; init; }

        public FxEmitter Emitter { get; init; } = FxEmitter.Area;
        public double EmitX { get; init; } = 0.5;
        public double EmitY { get; init; } = 0.5;
        public double EmitRadius { get; init; }

        public FxRange Life { get; init; } = new FxRange(2, 4);
        public FxRange Speed { get; init; } = new FxRange(20, 60);
        public FxRange Angle { get; init; } = new FxRange(0, 360);

        public double Gravity { get; init; }
        public double Wind { get; init; }

        /// <summary>Cuánto empuja el viento del usuario a esta capa, en píxeles por segundo con el viento al máximo.</summary>
        public double WindInfluence { get; init; } = 60;
        public double Drag { get; init; }
        public double Turbulence { get; init; }
        public double TurbulenceFreq { get; init; } = 1;
        public bool Wrap { get; init; }

        public FxRange Spin { get; init; } = new FxRange(0, 0);
        public bool AlignToVelocity { get; init; }

        public FxRange Size { get; init; } = new FxRange(2, 4);

        /// <summary>Si es distinto de [0, 0], el tamaño es esta fracción del ANCHO del panel, acotada por <see cref="Size"/>.</summary>
        public FxRange SizeFrac { get; init; } = new FxRange(0, 0);

        /// <summary>Ancho / alto de las formas redondas (círculo, brillo, anillo, burbuja). 1 = redondo; 2,5 = elipse alargada.</summary>
        public double Aspect { get; init; } = 1;
        public FxCurve SizeOverLife { get; init; } = FxCurve.Constant(1);
        public FxRange Alpha { get; init; } = new FxRange(0.6, 1.0);
        public FxCurve AlphaOverLife { get; init; } = new FxCurve(new[] { (0.0, 0.0), (0.15, 1.0), (1.0, 0.0) });

        public IReadOnlyList<FxColor> Colors { get; init; } = new[] { FxColor.White };
        public FxColor? ColorTo { get; init; }

        public FxShape Shape { get; init; } = FxShape.Circle;
        public double Stretch { get; init; }
        public bool Tail { get; init; }

        /// <summary>Halo suave detrás de cada partícula: su tamaño en múltiplos del de la partícula (0 = sin halo).</summary>
        public double Halo { get; init; }
        public double HaloAlpha { get; init; } = 0.35;

        /// <summary>Balanceo de la rotación en grados (pétalos): oscila a la frecuencia de <see cref="TurbulenceFreq"/>.</summary>
        public double Swing { get; init; }

        /// <summary>Parpadeo de brillo: ritmo en Hz (cada partícula elige uno). [0, 0] = sin parpadeo.</summary>
        public FxRange Pulse { get; init; } = new FxRange(0, 0);

        /// <summary>Cuánto baja el brillo en el punto más bajo del parpadeo (0 = nada, 1 = se apaga del todo).</summary>
        public double PulseDepth { get; init; } = 0.4;
    }

    /// <summary>Capa de rayos: descargas ramificadas que caen desde arriba, con destello opcional de pantalla.</summary>
    public sealed record FxBoltLayer : FxLayer
    {
        public FxRange Interval { get; init; } = new FxRange(2, 6);
        public FxRange Life { get; init; } = new FxRange(0.15, 0.35);
        public int Segments { get; init; } = 12;
        public double Jitter { get; init; } = 0.12;
        public double BranchChance { get; init; } = 0.25;
        public int MaxBranches { get; init; } = 4;
        public double Width { get; init; } = 2;
        public FxColor Color { get; init; } = new FxColor(0xD6, 0xE8, 0xFF);
        public double Flash { get; init; } = 0.25;
        public FxRange OriginX { get; init; } = new FxRange(0.15, 0.85);
        public FxRange Reach { get; init; } = new FxRange(0.55, 0.95);
        public double Drift { get; init; } = 0.15;
    }

    /// <summary>
    /// Capa de cortinas (aurora): bandas anchas y suaves que ondulan despacio, con degradado vertical y rayos difusos encima.
    /// Con una sola entrada en <c>colors</c> las cortinas alternan ese color y otro con el matiz girado 55°; con varias,
    /// cada cortina usa la suya por orden. La densidad del usuario cambia cuántas se ven.
    /// </summary>
    public sealed record FxCurtainLayer : FxLayer
    {
        public int Count { get; init; } = 4;
        public FxRange BaseY { get; init; } = new FxRange(0.55, 0.85);       // altura de la base, fracción del alto del panel
        public FxRange Height { get; init; } = new FxRange(0.50, 0.85);      // alto de la cortina, fracción del alto del panel
        public FxRange Amplitude { get; init; } = new FxRange(8, 22);        // amplitud de la onda en píxeles
        public FxRange WaveSpeed { get; init; } = new FxRange(0.25, 0.6);    // radianes por segundo (el sentido se sortea)
        public FxRange Alpha { get; init; } = new FxRange(0.40, 0.65);
        public IReadOnlyList<FxColor> Colors { get; init; } = new[] { new FxColor(0x3D, 0xFF, 0xB0) };
        public bool Rays { get; init; } = true;
    }

    /// <summary>Efecto completo: una o varias capas dibujadas en orden.</summary>
    public sealed record FxDefinition(string Name, IReadOnlyList<FxLayer> Layers, bool Behind = false, bool AllowColor = false)
    {
        public int TotalParticles => Layers.OfType<FxParticleLayer>().Sum(l => l.Max);

        /// <summary>
        /// Intervalo mínimo entre fotogramas que conviene a este efecto (cada fotograma de una ventana transparente cuesta GPU):
        /// rápido (lluvia, rayos) → 60 fps; lento (polvo, deriva) → 20 fps; el resto → 30 fps.
        /// </summary>
        public double SuggestedFrameSeconds
        {
            get
            {
                if (Layers.OfType<FxBoltLayer>().Any()) return 0.0145;
                var particles = Layers.OfType<FxParticleLayer>().ToList();
                if (particles.Count == 0) return Layers.OfType<FxCurtainLayer>().Any() ? 0.046 : 0.028;   // las cortinas se mueven < 1 px por fotograma

                // Velocidad máxima aproximada: la inicial más lo que puede ganar por gravedad en los primeros 2 s.
                double fastest = particles.Max(l => l.Speed.Max + Math.Abs(l.Gravity) * Math.Min(l.Life.Max, 2.0));
                double spin = particles.Max(l => Math.Max(Math.Abs(l.Spin.Min), Math.Abs(l.Spin.Max)));
                if (fastest >= 300) return 0.0145;
                if (fastest <= 40 && spin <= 90) return 0.046;
                return 0.028;
            }
        }
    }
}
