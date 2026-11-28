using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace KUID.Services
{
    /// <summary>
    /// Lee y VALIDA un efecto del motor v2 (JSON). Lo que llega de fuera nunca se confía: cada valor se comprueba y se
    /// acota a un rango seguro, y lo que no encaja descarta la capa (no el efecto entero). Los nombres de propiedad no
    /// distinguen mayúsculas. LÓGICA PURA (sin WPF). Referencia del formato: docs/FORMATO_EFECTOS.md.
    /// </summary>
    public static class FxParser
    {
        public const int EngineVersion = 2;
        public const int MaxLayers = 6;
        public const int MaxParticlesPerLayer = 300;
        public const int MaxTotalParticles = 600;
        public const int MaxCurvePoints = 8;
        public const int MaxColors = 5;
        public const int MaxCurtains = 6;
        public const int MaxNameLength = 40;

        private static readonly JsonDocumentOptions Options = new JsonDocumentOptions
        {
            MaxDepth = 8,
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        };

        /// <summary>
        /// ¿Es un efecto del motor v2 (tiene «engine»: 2)? Comprobación barata para que el cargador de mods decida por qué camino ir;
        /// los mods antiguos (Type / Color / ParticleSpeed…) devuelven false.
        /// </summary>
        public static bool IsEngineV2(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            if (json[0] == '\uFEFF') json = json.Substring(1);
            try
            {
                using JsonDocument doc = JsonDocument.Parse(json, Options);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
                return new Obj(doc.RootElement).TryGet("engine", out JsonElement e) &&
                       e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out int v) && v == EngineVersion;
            }
            catch (JsonException) { return false; }
        }

        public static bool TryParse(string? json, out FxDefinition definition, out int skippedLayers, out string error)
        {
            definition = new FxDefinition(string.Empty, Array.Empty<FxLayer>());
            skippedLayers = 0;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json)) { error = "Efecto vacío."; return false; }
            if (json[0] == '\uFEFF') json = json.Substring(1);

            try
            {
                using JsonDocument doc = JsonDocument.Parse(json, Options);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) { error = "El efecto debe ser un objeto JSON."; return false; }

                var root = new Obj(doc.RootElement);
                if (!root.TryGet("engine", out JsonElement eng) || eng.ValueKind != JsonValueKind.Number ||
                    !eng.TryGetInt32(out int version) || version != EngineVersion)
                {
                    error = $"Falta «engine»: {EngineVersion} (efecto del motor v2).";
                    return false;
                }
                if (!root.TryGet("layers", out JsonElement layersEl) || layersEl.ValueKind != JsonValueKind.Array)
                {
                    error = "Falta la lista «layers».";
                    return false;
                }

                var layers = new List<FxLayer>();
                foreach (JsonElement el in layersEl.EnumerateArray())
                {
                    if (layers.Count >= MaxLayers) { skippedLayers++; continue; }
                    FxLayer? layer = el.ValueKind == JsonValueKind.Object ? ParseLayer(new Obj(el)) : null;
                    if (layer != null) layers.Add(layer); else skippedLayers++;
                }
                if (layers.Count == 0) { error = "El efecto no tiene capas válidas."; return false; }

                layers = CapTotalParticles(layers);
                string name = Clean(root.Str("name"), MaxNameLength);
                bool behind = root.Bool("behind", false, out bool b) && b;   // valor no booleano → se ignora
                bool allowColor = root.Bool("allowColor", false, out bool ac) && ac;
                definition = new FxDefinition(name, layers, behind, allowColor);
                return true;
            }
            catch (JsonException ex)
            {
                error = "JSON no válido: " + ex.Message;
                return false;
            }
        }

        // ── Capas ──────────────────────────────────────────────────────────────
        private static FxLayer? ParseLayer(Obj o)
        {
            switch (o.Str("type")?.Trim().ToLowerInvariant())
            {
                case "particles": return ParseParticles(o);
                case "bolt": return ParseBolt(o);
                case "curtain": return ParseCurtain(o);
                default: return null;   // tipo desconocido (p. ej. de una versión futura): se omite la capa
            }
        }

        private static FxParticleLayer? ParseParticles(Obj o)
        {
            var d = new FxParticleLayer();
            if (!o.Int("max", d.Max, 1, MaxParticlesPerLayer, out int max)) return null;
            if (!o.Num("rate", d.Rate, 0, 400, out double rate)) return null;
            if (!o.Num("prewarm", d.Prewarm, 0, 10, out double prewarm)) return null;
            if (!o.Num("emitX", d.EmitX, 0, 1, out double emitX)) return null;
            if (!o.Num("emitY", d.EmitY, 0, 1, out double emitY)) return null;
            if (!o.Num("emitRadius", d.EmitRadius, 0, 400, out double emitRadius)) return null;
            if (!o.Range("life", d.Life, 0.05, 600, out FxRange life)) return null;
            if (!o.Range("speed", d.Speed, 0, 800, out FxRange speed)) return null;
            if (!o.Range("angle", d.Angle, -720, 720, out FxRange angle)) return null;
            if (!o.Num("gravity", d.Gravity, -600, 600, out double gravity)) return null;
            if (!o.Num("wind", d.Wind, -300, 300, out double wind)) return null;
            if (!o.Num("drag", d.Drag, 0, 5, out double drag)) return null;
            if (!o.Num("turbulence", d.Turbulence, 0, 200, out double turbulence)) return null;
            if (!o.Num("turbulenceFreq", d.TurbulenceFreq, 0.1, 10, out double turbulenceFreq)) return null;
            if (!o.Bool("wrap", d.Wrap, out bool wrap)) return null;
            if (!o.Range("spin", d.Spin, -720, 720, out FxRange spin)) return null;
            if (!o.Bool("alignToVelocity", d.AlignToVelocity, out bool align)) return null;
            if (!o.Range("size", d.Size, 0.5, 1000, out FxRange size)) return null;
            if (!o.Curve("sizeOverLife", d.SizeOverLife, 0, 10, out FxCurve sizeCurve)) return null;
            if (!o.Range("alpha", d.Alpha, 0, 1, out FxRange alpha)) return null;
            if (!o.Curve("alphaOverLife", d.AlphaOverLife, 0, 1, out FxCurve alphaCurve)) return null;
            if (!o.Num("stretch", d.Stretch, 0, 30, out double stretch)) return null;
            if (!o.Bool("tail", d.Tail, out bool tail)) return null;
            if (!o.Range("pulse", d.Pulse, 0, 10, out FxRange pulse)) return null;
            if (!o.Num("pulseDepth", d.PulseDepth, 0, 1, out double pulseDepth)) return null;
            if (!o.Num("count", d.Count, 0, 400, out double count)) return null;
            if (!o.Num("windInfluence", d.WindInfluence, 0, 400, out double windInfluence)) return null;
            if (!o.Num("halo", d.Halo, 0, 12, out double halo)) return null;
            if (!o.Num("haloAlpha", d.HaloAlpha, 0, 1, out double haloAlpha)) return null;
            if (!o.Num("swing", d.Swing, 0, 180, out double swing)) return null;
            if (!o.Range("sizeFrac", d.SizeFrac, 0, 2, out FxRange sizeFrac)) return null;
            if (!o.Num("aspect", d.Aspect, 0.2, 6, out double aspect)) return null;

            // Valores tolerantes: un nombre desconocido (p. ej. una forma de una versión futura) cae al valor por defecto.
            FxEmitter emitter = ParseEnum(o.Str("emit"), FxEmitter.Area);
            FxShape shape = ParseEnum(o.Str("shape"), FxShape.Circle);

            IReadOnlyList<FxColor> colors = ReadColors(o, d.Colors);

            FxColor? colorTo = FxColor.TryParse(o.Str("colorTo"), out FxColor to) ? to : (FxColor?)null;

            return new FxParticleLayer
            {
                Max = max, Rate = rate, Prewarm = prewarm,
                Emitter = emitter, EmitX = emitX, EmitY = emitY, EmitRadius = emitRadius,
                Life = life, Speed = speed, Angle = angle,
                Gravity = gravity, Wind = wind, Drag = drag, Turbulence = turbulence, TurbulenceFreq = turbulenceFreq, Wrap = wrap,
                Spin = spin, AlignToVelocity = align,
                Size = size, SizeOverLife = sizeCurve, Alpha = alpha, AlphaOverLife = alphaCurve,
                Colors = colors, ColorTo = colorTo, Shape = shape, Stretch = stretch, Tail = tail,
                Pulse = pulse, PulseDepth = pulseDepth,
                Count = count, WindInfluence = windInfluence, Halo = halo, HaloAlpha = haloAlpha, Swing = swing,
                SizeFrac = sizeFrac, Aspect = aspect
            };
        }

        /// <summary>«colors»: lista de hasta 5 (los inválidos se saltan) o un solo «color». Sin ninguno válido, el valor por defecto.</summary>
        private static IReadOnlyList<FxColor> ReadColors(Obj o, IReadOnlyList<FxColor> fallback)
        {
            var colors = new List<FxColor>();
            if (o.TryGet("colors", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement c in list.EnumerateArray())
                {
                    if (colors.Count >= MaxColors) break;
                    if (c.ValueKind == JsonValueKind.String && FxColor.TryParse(c.GetString(), out FxColor fc)) colors.Add(fc);
                }
            }
            else if (FxColor.TryParse(o.Str("color"), out FxColor single)) colors.Add(single);
            return colors.Count > 0 ? colors : fallback;
        }

        private static FxCurtainLayer? ParseCurtain(Obj o)
        {
            var d = new FxCurtainLayer();
            if (!o.Int("count", d.Count, 1, MaxCurtains, out int count)) return null;
            if (!o.Range("baseY", d.BaseY, 0.1, 1.0, out FxRange baseY)) return null;
            if (!o.Range("height", d.Height, 0.1, 1.0, out FxRange height)) return null;
            if (!o.Range("amplitude", d.Amplitude, 0, 80, out FxRange amplitude)) return null;
            if (!o.Range("waveSpeed", d.WaveSpeed, 0.05, 3, out FxRange waveSpeed)) return null;
            if (!o.Range("alpha", d.Alpha, 0, 1, out FxRange alpha)) return null;
            if (!o.Bool("rays", d.Rays, out bool rays)) return null;

            return new FxCurtainLayer
            {
                Count = count, BaseY = baseY, Height = height, Amplitude = amplitude, WaveSpeed = waveSpeed,
                Alpha = alpha, Rays = rays, Colors = ReadColors(o, d.Colors)
            };
        }

        private static FxBoltLayer? ParseBolt(Obj o)
        {
            var d = new FxBoltLayer();
            if (!o.Range("interval", d.Interval, 0.2, 60, out FxRange interval)) return null;
            if (!o.Range("life", d.Life, 0.05, 2, out FxRange life)) return null;
            if (!o.Int("segments", d.Segments, 4, 24, out int segments)) return null;
            if (!o.Num("jitter", d.Jitter, 0.02, 0.4, out double jitter)) return null;
            if (!o.Num("branchChance", d.BranchChance, 0, 0.6, out double branchChance)) return null;
            if (!o.Int("maxBranches", d.MaxBranches, 0, 8, out int maxBranches)) return null;
            if (!o.Num("width", d.Width, 0.5, 8, out double width)) return null;
            if (!o.Num("flash", d.Flash, 0, 0.8, out double flash)) return null;
            if (!o.Range("originX", d.OriginX, 0, 1, out FxRange originX)) return null;
            if (!o.Range("reach", d.Reach, 0.3, 1, out FxRange reach)) return null;
            if (!o.Num("drift", d.Drift, 0, 0.5, out double drift)) return null;

            FxColor color = FxColor.TryParse(o.Str("color"), out FxColor c) ? c : d.Color;

            return new FxBoltLayer
            {
                Interval = interval, Life = life, Segments = segments, Jitter = jitter,
                BranchChance = branchChance, MaxBranches = maxBranches, Width = width, Color = color,
                Flash = flash, OriginX = originX, Reach = reach, Drift = drift
            };
        }

        /// <summary>Si la suma de partículas de todas las capas pasa del tope, se reducen todas en proporción.</summary>
        private static List<FxLayer> CapTotalParticles(List<FxLayer> layers)
        {
            int total = layers.OfType<FxParticleLayer>().Sum(l => l.Max);
            if (total <= MaxTotalParticles) return layers;
            double k = (double)MaxTotalParticles / total;
            return layers.Select(l => l is FxParticleLayer p ? p with { Max = Math.Max(1, (int)(p.Max * k)) } : l).ToList();
        }

        private static T ParseEnum<T>(string? text, T fallback) where T : struct, Enum
        {
            string? s = text?.Trim();
            if (string.IsNullOrEmpty(s) || char.IsDigit(s[0]) || s[0] == '-') return fallback;
            return Enum.TryParse(s, true, out T value) && Enum.IsDefined(typeof(T), value) ? value : fallback;
        }

        private static string Clean(string? s, int max)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            string cleaned = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
            return cleaned.Length > max ? cleaned.Substring(0, max).TrimEnd() : cleaned;
        }

        // ── Lectura tipada de un objeto JSON (sin distinguir mayúsculas) ───────
        private sealed class Obj
        {
            private readonly Dictionary<string, JsonElement> _d = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);

            public Obj(JsonElement element)
            {
                foreach (JsonProperty p in element.EnumerateObject()) _d[p.Name] = p.Value;
            }

            public bool TryGet(string name, out JsonElement value) => _d.TryGetValue(name, out value);

            public string? Str(string name) =>
                _d.TryGetValue(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

            /// <summary>Ausente → valor por defecto; presente pero no numérico → false (capa inválida); si no, acotado a [min, max].</summary>
            public bool Num(string name, double def, double min, double max, out double value)
            {
                value = def;
                if (!_d.TryGetValue(name, out JsonElement v)) return true;
                if (!ReadNumber(v, out double n)) return false;
                value = Math.Clamp(n, min, max);
                return true;
            }

            public bool Int(string name, int def, int min, int max, out int value)
            {
                value = def;
                if (!Num(name, def, min, max, out double n)) return false;
                value = (int)Math.Round(n);
                return true;
            }

            public bool Bool(string name, bool def, out bool value)
            {
                value = def;
                if (!_d.TryGetValue(name, out JsonElement v)) return true;
                if (v.ValueKind == JsonValueKind.True) { value = true; return true; }
                if (v.ValueKind == JsonValueKind.False) { value = false; return true; }
                return false;
            }

            /// <summary>Un número (fijo) o [a, b] (en cualquier orden).</summary>
            public bool Range(string name, FxRange def, double min, double max, out FxRange value)
            {
                value = def;
                if (!_d.TryGetValue(name, out JsonElement v)) return true;

                double a, b;
                if (v.ValueKind == JsonValueKind.Number)
                {
                    if (!ReadNumber(v, out a)) return false;
                    b = a;
                }
                else if (v.ValueKind == JsonValueKind.Array)
                {
                    var items = v.EnumerateArray().ToList();
                    if (items.Count < 1 || items.Count > 2) return false;
                    if (!ReadNumber(items[0], out a)) return false;
                    if (items.Count == 2) { if (!ReadNumber(items[1], out b)) return false; }
                    else b = a;
                }
                else return false;

                a = Math.Clamp(a, min, max);
                b = Math.Clamp(b, min, max);
                value = new FxRange(Math.Min(a, b), Math.Max(a, b));
                return true;
            }

            /// <summary>Curva: lista de números (repartidos a partes iguales en la vida) o de pares [t, valor].</summary>
            public bool Curve(string name, FxCurve def, double min, double max, out FxCurve value)
            {
                value = def;
                if (!_d.TryGetValue(name, out JsonElement v)) return true;
                if (v.ValueKind != JsonValueKind.Array) return false;

                var items = v.EnumerateArray().Take(MaxCurvePoints).ToList();
                if (items.Count == 0) return false;

                var points = new List<(double T, double V)>();
                bool numbers = items.All(i => i.ValueKind == JsonValueKind.Number);
                bool pairs = items.All(i => i.ValueKind == JsonValueKind.Array);
                if (!numbers && !pairs) return false;

                for (int i = 0; i < items.Count; i++)
                {
                    if (numbers)
                    {
                        if (!ReadNumber(items[i], out double val)) return false;
                        double t = items.Count == 1 ? 0 : (double)i / (items.Count - 1);
                        points.Add((t, Math.Clamp(val, min, max)));
                    }
                    else
                    {
                        var pair = items[i].EnumerateArray().ToList();
                        if (pair.Count != 2 || !ReadNumber(pair[0], out double t) || !ReadNumber(pair[1], out double val)) return false;
                        points.Add((Math.Clamp(t, 0, 1), Math.Clamp(val, min, max)));
                    }
                }
                value = new FxCurve(points);
                return true;
            }

            private static bool ReadNumber(JsonElement e, out double n)
            {
                n = 0;
                return e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out n) && !double.IsNaN(n) && !double.IsInfinity(n);
            }
        }
    }
}
