using System;

namespace KUID.Services
{
    public enum ParticleKind { Rain, Snow, Embers, Starfield, Aurora, Fireflies, Bubbles, Meteors, Petals, Bokeh, Fog }

    /// <summary>Estado de una partícula. Los campos se reinterpretan según el tema (ver <see cref="ParticleField"/>).</summary>
    public struct Particle
    {
        public double X, Y, VX, VY, Size, Alpha, Phase, Life;
    }

    /// <summary>Catálogo de temas de partículas y límites de personalización. LÓGICA PURA (sin WPF).</summary>
    public static class AnimationThemes
    {
        public const double MinSpeed = 0.1,  MaxSpeed = 4.0;
        public const double MinDensity = 0.0, MaxDensity = 3.0;
        public const double MinBrightness = 0.2, MaxBrightness = 2.0;
        public const double MinSize = 0.5, MaxSize = 2.5;
        public const double MinWind = -1.0, MaxWind = 1.0;

        public static double ClampSpeed(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 1.0 : Math.Clamp(v, MinSpeed, MaxSpeed);

        public static double ClampDensity(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 1.0 : Math.Clamp(v, MinDensity, MaxDensity);

        public static double ClampBrightness(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 1.0 : Math.Clamp(v, MinBrightness, MaxBrightness);

        public static double ClampSize(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 1.0 : Math.Clamp(v, MinSize, MaxSize);

        public static double ClampWind(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : Math.Clamp(v, MinWind, MaxWind);

        /// <summary>«fx-rain» → Rain. Los temas antiguos (pulse, glow…) no son de partículas y devuelven false.</summary>
        public static bool TryGetKind(string? themeId, out ParticleKind kind)
        {
            kind = ParticleKind.Rain;
            if (string.IsNullOrWhiteSpace(themeId)) return false;
            string id = themeId.Trim().ToLowerInvariant();
            return id.StartsWith("fx-", StringComparison.Ordinal) && TryParseTypeName(id.Substring(3), out kind);
        }

        /// <summary>Nombre de tipo para mods .kuid: «rain», «snow», «embers», «starfield», «aurora», «fireflies», «bubbles», «meteors» (también con prefijo «fx-»).</summary>
        public static bool TryParseTypeName(string? name, out ParticleKind kind)
        {
            kind = ParticleKind.Rain;
            if (string.IsNullOrWhiteSpace(name)) return false;
            string n = name.Trim().ToLowerInvariant();
            if (n.StartsWith("fx-", StringComparison.Ordinal)) n = n.Substring(3);
            switch (n)
            {
                case "rain":      kind = ParticleKind.Rain;      return true;
                case "snow":      kind = ParticleKind.Snow;      return true;
                case "embers":    kind = ParticleKind.Embers;    return true;
                case "starfield":
                case "stars":
                case "star":      kind = ParticleKind.Starfield; return true;   // «fx-stars» es el id que usa la ventana de ajustes
                case "aurora":    kind = ParticleKind.Aurora;    return true;
                case "fireflies":
                case "firefly":   kind = ParticleKind.Fireflies; return true;
                case "bubbles":
                case "bubble":    kind = ParticleKind.Bubbles;   return true;
                case "meteors":
                case "meteor":    kind = ParticleKind.Meteors;   return true;
                case "petals":
                case "petal":
                case "sakura":    kind = ParticleKind.Petals;    return true;
                case "bokeh":
                case "orbs":
                case "orb":       kind = ParticleKind.Bokeh;     return true;
                case "fog":
                case "mist":
                case "niebla":    kind = ParticleKind.Fog;       return true;
                default:          return false;
            }
        }

        public static string DefaultColor(ParticleKind kind) => kind switch
        {
            ParticleKind.Rain      => "#8FB8FF",
            ParticleKind.Snow      => "#FFFFFF",
            ParticleKind.Embers    => "#FF8A3D",
            ParticleKind.Starfield => "#FFFFE0",
            ParticleKind.Aurora    => "#3DFFB0",
            ParticleKind.Fireflies => "#C8FF5A",
            ParticleKind.Bubbles   => "#9FD8FF",
            ParticleKind.Meteors   => "#FFFFFF",
            ParticleKind.Petals    => "#FFB7D5",
            ParticleKind.Bokeh     => "#7FB8FF",
            ParticleKind.Fog       => "#C8D8E8",
            _                      => "#FFFFFF"
        };

        /// <summary>«#3DFFB0, #38BDF8, f0f» → «#3DFFB0,#38BDF8,#FF00FF». Descarta lo inválido; máx. 5 colores; vacío = automático.</summary>
        public static string NormalizeColorList(string? list)
        {
            if (string.IsNullOrWhiteSpace(list)) return string.Empty;
            var ok = new System.Collections.Generic.List<string>();
            foreach (string part in list.Split(',', ';', ' '))
            {
                string c = NormalizeColor(part);
                if (c.Length > 0 && ok.Count < 5) ok.Add(c);
            }
            return string.Join(",", ok);
        }

        /// <summary>«f80», «#FF8800» o «ff8800» → «#FF8800». Cualquier otra cosa (incluido vacío) → cadena vacía = «usar el color del tema».</summary>
        public static string NormalizeColor(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return string.Empty;
            string h = hex.Trim();
            if (h.StartsWith("#", StringComparison.Ordinal)) h = h.Substring(1);

            if (h.Length == 3) h = string.Concat(h[0], h[0], h[1], h[1], h[2], h[2]);
            if (h.Length != 6) return string.Empty;

            foreach (char c in h)
                if (!Uri.IsHexDigit(c)) return string.Empty;

            return "#" + h.ToUpperInvariant();
        }
    }

    /// <summary>
    /// Simulación de partículas de un tema animado. NO dibuja nada: <c>Views/ParticleOverlay</c> la pinta.
    ///
    /// Reinterpretación de campos por tema:
    ///  • Rain      — Size = largo de la gota, VX/VY = velocidad (px/s).
    ///  • Snow      — Phase = fase del vaivén lateral.
    ///  • Embers    — Life = segundos de vida restantes (el alpha decae con ella).
    ///  • Starfield — VX = ritmo de parpadeo, VY = brillo base, Life = deriva lenta (px/s); Alpha se recalcula.
    ///  • Aurora    — «cortina»: Y = altura base, Size = alto de la cortina, VY = amplitud de la onda,
    ///                VX = velocidad de la onda, Life = matiz (0..1) para mezclar dos tonos.
    ///  • Fireflies — VX/VY = deambular suave, Life = ritmo del pulso, Phase = fase del pulso.
    ///  • Bubbles   — Phase = fase del vaivén lateral.
    ///  • Petals    — Phase = sway, Life = giro inicial; Bokeh — Life = brillo base; Fog — nubes grandes que derivan.
    ///  • Meteors   — Phase 0 = esperando (Life = segundos hasta lanzarse), 1 = en vuelo (Life = vida restante).
    ///
    /// Coste acotado: máximo <see cref="MaxParticles"/> partículas; densidad 0 = ninguna.
    /// </summary>
    public sealed class ParticleField
    {
        public const int MaxParticles = 220;

        private readonly Random _rng;
        private Particle[] _p = new Particle[16];
        private int _n;
        private double _w, _h;
        private double _speed = 1.0, _density = 1.0, _wind = 0.0;

        public ParticleKind Kind { get; }
        public double Width  => _w;
        public double Height => _h;
        public int Count     => _n;
        public ReadOnlySpan<Particle> Particles => new ReadOnlySpan<Particle>(_p, 0, _n);

        public double Speed
        {
            get => _speed;
            set => _speed = AnimationThemes.ClampSpeed(value);
        }

        /// <summary>Viento lateral -1 (izquierda) … +1 (derecha). Afecta lluvia, nieve, brasas y burbujas.</summary>
        public double Wind
        {
            get => _wind;
            set => _wind = AnimationThemes.ClampWind(value);
        }

        public double Density
        {
            get => _density;
            set
            {
                double v = AnimationThemes.ClampDensity(value);
                if (v == _density) return;
                _density = v;
                Adjust();
            }
        }

        public ParticleField(ParticleKind kind, int? seed = null)
        {
            Kind = kind;
            _rng = seed.HasValue ? new Random(seed.Value) : new Random();
        }

        public void Resize(double width, double height)
        {
            double w = double.IsNaN(width)  || double.IsInfinity(width)  ? 0 : Math.Max(0, width);
            double h = double.IsNaN(height) || double.IsInfinity(height) ? 0 : Math.Max(0, height);
            if (w == _w && h == _h) return;
            _w = w; _h = h;
            Adjust();
        }

        /// <summary>Avanza la simulación. dt en segundos; se acota a 0.1 s para que una pausa larga no «teletransporte» nada.</summary>
        public void Step(double dtSeconds)
        {
            if (_n == 0 || double.IsNaN(dtSeconds)) return;
            double dt = Math.Clamp(dtSeconds, 0, 0.1);
            if (dt == 0) return;
            double s = dt * _speed;

            for (int i = 0; i < _n; i++)
            {
                ref Particle p = ref _p[i];
                switch (Kind)
                {
                    case ParticleKind.Rain:
                        p.X += (p.VX + _wind * 140) * s;
                        p.Y += p.VY * s;
                        if (p.Y - p.Size > _h || p.X < -90 || p.X > _w + 90) Spawn(ref p, initial: false);
                        break;

                    case ParticleKind.Snow:
                        p.Phase += s * 1.5;
                        p.X += (p.VX + Math.Sin(p.Phase) * 14 + _wind * 45) * s;
                        p.Y += p.VY * s;
                        if (p.Y > _h + 4) Spawn(ref p, initial: false);
                        else if (p.X < -4) p.X += _w + 8;
                        else if (p.X > _w + 4) p.X -= _w + 8;
                        break;

                    case ParticleKind.Embers:
                        p.Phase += s * 2;
                        p.X += (p.VX + Math.Sin(p.Phase) * 10 + _wind * 30) * s;
                        p.Y += p.VY * s;
                        p.Life -= s;
                        p.Alpha = Math.Clamp(p.Life / 1.5, 0, 1) * 0.85;
                        if (p.Life <= 0 || p.Y < -4 || p.X < -12 || p.X > _w + 12) Spawn(ref p, initial: false);
                        break;

                    case ParticleKind.Starfield:
                        p.Phase += p.VX * s;
                        p.X += p.Life * s;                                   // deriva lenta (paralaje)
                        if (p.X > _w + 2) p.X = -2;
                        p.Alpha = Math.Clamp(p.VY * (0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(p.Phase))), 0, 1);
                        break;

                    case ParticleKind.Aurora:
                        p.Phase += p.VX * s;
                        break;

                    case ParticleKind.Fireflies:
                    {
                        p.Phase += s * p.Life;
                        p.VX += R(-1, 1) * 60 * s;
                        p.VY += R(-1, 1) * 60 * s;
                        double sp = Math.Sqrt(p.VX * p.VX + p.VY * p.VY);
                        if (sp > 26) { p.VX *= 26 / sp; p.VY *= 26 / sp; }
                        p.X += p.VX * s;
                        p.Y += p.VY * s;
                        if (p.X < -10) p.X = _w + 10; else if (p.X > _w + 10) p.X = -10;
                        if (p.Y < -10) p.Y = _h + 10; else if (p.Y > _h + 10) p.Y = -10;
                        double g = 0.5 + 0.5 * Math.Sin(p.Phase);
                        p.Alpha = Math.Clamp(0.08 + 0.92 * g * g, 0, 1);
                        break;
                    }

                    case ParticleKind.Bubbles:
                        p.Phase += s * 1.2;
                        p.X += (p.VX + Math.Sin(p.Phase) * 9 + _wind * 20) * s;
                        p.Y += p.VY * s;
                        if (p.Y < -p.Size - 4) Spawn(ref p, initial: false);
                        else if (p.X < -12) p.X += _w + 24;
                        else if (p.X > _w + 12) p.X -= _w + 24;
                        break;

                    case ParticleKind.Petals:
                        p.Phase += s * 1.3;
                        p.X += (p.VX + Math.Sin(p.Phase) * 16 + _wind * 40) * s;
                        p.Y += p.VY * s;
                        if (p.Y > _h + 8) Spawn(ref p, initial: false);
                        else if (p.X < -8) p.X += _w + 16;
                        else if (p.X > _w + 8) p.X -= _w + 16;
                        break;

                    case ParticleKind.Bokeh:
                        p.Phase += s * 0.5;
                        p.X += p.VX * s;
                        p.Y += p.VY * s;
                        if (p.X < -p.Size) p.X = _w + p.Size; else if (p.X > _w + p.Size) p.X = -p.Size;
                        if (p.Y < -p.Size) p.Y = _h + p.Size; else if (p.Y > _h + p.Size) p.Y = -p.Size;
                        p.Alpha = Math.Clamp(p.Life * (0.65 + 0.35 * Math.Sin(p.Phase)), 0, 1);   // Life = brillo base
                        break;

                    case ParticleKind.Fog:
                        p.X += p.VX * s;
                        if (p.VX > 0 && p.X > _w + p.Size) p.X = -p.Size;
                        else if (p.VX < 0 && p.X < -p.Size) p.X = _w + p.Size;
                        break;

                    case ParticleKind.Meteors:
                        if (p.Phase < 0.5)
                        {
                            p.Life -= s;
                            if (p.Life <= 0) LaunchMeteor(ref p);
                        }
                        else
                        {
                            p.X += p.VX * s;
                            p.Y += p.VY * s;
                            p.Life -= s;
                            p.Alpha = 0.95 * Math.Clamp(p.Life / 0.4, 0, 1);
                            if (p.Life <= 0) ParkMeteor(ref p, initial: false);
                        }
                        break;
                }
            }
        }

        // ── Interno ───────────────────────────────────────────────────────────

        private static double AreaPerParticle(ParticleKind kind) => kind switch
        {
            ParticleKind.Rain      => 2500,
            ParticleKind.Snow      => 3500,
            ParticleKind.Embers    => 5000,
            ParticleKind.Starfield => 1800,
            ParticleKind.Fireflies => 14000,
            ParticleKind.Bubbles   => 9000,
            ParticleKind.Meteors   => 45000,
            ParticleKind.Petals    => 9000,
            ParticleKind.Bokeh     => 22000,
            ParticleKind.Fog       => 70000,
            _                      => 1
        };

        private int TargetCount()
        {
            if (_w < 8 || _h < 8 || _density <= 0) return 0;
            if (Kind == ParticleKind.Aurora)
                return (int)Math.Round(Math.Min(6, 2 + _density * 2));
            double raw = _w * _h / AreaPerParticle(Kind) * _density;
            if (Kind == ParticleKind.Meteors) return (int)Math.Clamp(Math.Round(raw), 1, 8);
            if (Kind == ParticleKind.Fog)     return (int)Math.Clamp(Math.Round(raw), 2, 12);
            return (int)Math.Min(MaxParticles, Math.Round(raw));
        }

        /// <summary>Ajusta la cantidad sin tocar las que ya existen (redimensionar un panel no las reinicia).</summary>
        private void Adjust()
        {
            int target = TargetCount();
            if (target > _p.Length)
                Array.Resize(ref _p, Math.Max(target, _p.Length * 2));

            for (int i = _n; i < target; i++)
                Spawn(ref _p[i], initial: true);

            _n = target;
        }

        private double R(double a, double b) => a + _rng.NextDouble() * (b - a);

        private void ParkMeteor(ref Particle p, bool initial)
        {
            p = default;                                   // Phase 0, Alpha 0, X = Y = 0
            p.Life = initial ? R(0.3, 4) : R(1.5, 7);      // segundos hasta el próximo lanzamiento
        }

        private void LaunchMeteor(ref Particle p)
        {
            p.Phase = 1;
            p.X = R(0.2, 1.0) * _w;
            p.Y = R(-0.1, 0.4) * _h;
            p.VX = -R(220, 360);
            p.VY = R(150, 250);
            p.Size = R(45, 95);                            // largo de la cola
            p.Life = R(0.8, 1.3);
            p.Alpha = 0.95;
        }

        private void Spawn(ref Particle p, bool initial)
        {
            p = default;
            switch (Kind)
            {
                case ParticleKind.Rain:
                    p.X = R(-40, _w + 60);
                    p.Y = initial ? R(0, _h) : R(-30, -5);
                    p.VX = R(-45, -25);
                    p.VY = R(380, 620);
                    p.Size = R(8, 18);
                    p.Alpha = R(0.25, 0.6);
                    break;

                case ParticleKind.Snow:
                    p.X = R(0, _w);
                    p.Y = initial ? R(0, _h) : R(-8, 0);
                    p.VX = R(-8, 8);
                    p.VY = R(18, 50);
                    p.Size = R(1.2, 3.4);
                    p.Alpha = R(0.4, 0.9);
                    p.Phase = R(0, Math.PI * 2);
                    break;

                case ParticleKind.Embers:
                    p.X = R(0, _w);
                    p.Y = initial ? R(0, _h) : _h + R(0, 10);
                    p.VX = R(-6, 6);
                    p.VY = -R(25, 70);
                    p.Size = R(0.9, 2.8);
                    p.Life = R(2, 6);
                    p.Alpha = 0.6;
                    p.Phase = R(0, Math.PI * 2);
                    break;

                case ParticleKind.Starfield:
                    p.X = R(0, _w);
                    p.Y = R(0, _h);
                    p.Size = R(0.7, 2.0);
                    p.VX = R(0.8, 2.5);          // ritmo de parpadeo
                    p.VY = R(0.3, 0.9);          // brillo base
                    p.Life = R(0.3, 3.5) * p.Size;   // deriva lenta: las grandes (cercanas) se mueven más
                    p.Phase = R(0, Math.PI * 2);
                    p.Alpha = p.VY;
                    break;

                case ParticleKind.Aurora:
                    p.X = R(0, _w);                                  // sin uso (la cortina ocupa todo el ancho)
                    p.Y = R(0.55, 0.85) * _h;                        // altura base (la cortina sube desde aquí)
                    p.Size = R(0.50, 0.85) * _h;                     // alto de la cortina
                    p.VY = R(8, 22);                                 // amplitud de la onda
                    p.VX = R(0.25, 0.6) * (_rng.NextDouble() < 0.5 ? -1 : 1);
                    p.Alpha = R(0.40, 0.65);
                    p.Phase = R(0, Math.PI * 2);
                    p.Life = _rng.NextDouble();                      // matiz
                    break;

                case ParticleKind.Fireflies:
                    p.X = R(0, _w);
                    p.Y = R(0, _h);
                    p.VX = R(-12, 12);
                    p.VY = R(-12, 12);
                    p.Size = R(1.4, 3.0);
                    p.Life = R(0.6, 1.6);
                    p.Phase = R(0, Math.PI * 2);
                    p.Alpha = 0.4;
                    break;

                case ParticleKind.Bubbles:
                    p.X = R(0, _w);
                    p.Y = initial ? R(0, _h) : _h + R(0, 20);
                    p.VX = R(-3, 3);
                    p.VY = -R(14, 48);
                    p.Size = R(2.5, 9);
                    p.Alpha = R(0.3, 0.6);
                    p.Phase = R(0, Math.PI * 2);
                    break;

                case ParticleKind.Petals:
                    p.X = R(0, _w);
                    p.Y = initial ? R(0, _h) : R(-12, -2);
                    p.VX = R(-8, 8);
                    p.VY = R(20, 46);
                    p.Size = R(2.4, 5.2);
                    p.Alpha = R(0.45, 0.9);
                    p.Phase = R(0, Math.PI * 2);
                    p.Life = R(0, Math.PI * 2);                      // giro inicial del pétalo
                    break;

                case ParticleKind.Bokeh:
                    p.X = R(0, _w);
                    p.Y = R(0, _h);
                    p.VX = R(-5, 5);
                    p.VY = R(-4, 4);
                    p.Size = R(8, 30);
                    p.Life = R(0.12, 0.30);                          // brillo base
                    p.Phase = R(0, Math.PI * 2);
                    p.Alpha = p.Life * 0.65;
                    break;

                case ParticleKind.Fog:
                    p.Size = Math.Clamp(_w * R(0.14, 0.30), 50, 260);
                    p.X = R(0, _w);
                    p.Y = R(0.25, 0.95) * _h;
                    p.VX = R(6, 18) * (_rng.NextDouble() < 0.5 ? -1 : 1);
                    p.Alpha = R(0.10, 0.22);
                    break;

                case ParticleKind.Meteors:
                    ParkMeteor(ref p, initial);
                    break;
            }
        }
    }
}
