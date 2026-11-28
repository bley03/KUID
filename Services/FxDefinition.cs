using System;
using System.Collections.Generic;
using System.Linq;

namespace KUID.Services
{
    /// <summary>Forma con la que el renderizador dibuja cada partícula.</summary>
    public enum FxShape { Circle, Glow, Streak, Square, Star, Petal, Ring }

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

        public FxEmitter Emitter { get; init; } = FxEmitter.Area;
        public double EmitX { get; init; } = 0.5;
        public double EmitY { get; init; } = 0.5;
        public double EmitRadius { get; init; }

        public FxRange Life { get; init; } = new FxRange(2, 4);
        public FxRange Speed { get; init; } = new FxRange(20, 60);
        public FxRange Angle { get; init; } = new FxRange(0, 360);

        public double Gravity { get; init; }
        public double Wind { get; init; }
        public double Drag { get; init; }
        public double Turbulence { get; init; }
        public double TurbulenceFreq { get; init; } = 1;
        public bool Wrap { get; init; }

        public FxRange Spin { get; init; } = new FxRange(0, 0);
        public bool AlignToVelocity { get; init; }

        public FxRange Size { get; init; } = new FxRange(2, 4);
        public FxCurve SizeOverLife { get; init; } = FxCurve.Constant(1);
        public FxRange Alpha { get; init; } = new FxRange(0.6, 1.0);
        public FxCurve AlphaOverLife { get; init; } = new FxCurve(new[] { (0.0, 0.0), (0.15, 1.0), (1.0, 0.0) });

        public IReadOnlyList<FxColor> Colors { get; init; } = new[] { FxColor.White };
        public FxColor? ColorTo { get; init; }

        public FxShape Shape { get; init; } = FxShape.Circle;
        public double Stretch { get; init; }
        public bool Tail { get; init; }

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
                if (particles.Count == 0) return 0.028;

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
