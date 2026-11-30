using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace KUID.Services.Fx
{
    /// <summary>Forma con la que se dibuja cada partícula de una capa.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum FxShape { Dot, Glow, Streak, Ring, Spark, Poly, Glyph, Flake, Petal, Cloud, Lightning, Leaf, Crystal, Blob }

    /// <summary>Zona del panel desde la que nacen las partículas.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum FxRegion { Area, Top, Bottom, Left, Right, Edges, Center, Cursor }

    /// <summary>Cómo cambia la opacidad a lo largo de la vida de la partícula.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum FxAlphaCurve { Constant, FadeOut, FadeInOut, Flicker, Pulse }

    /// <summary>Cómo cambia el tamaño a lo largo de la vida.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum FxSizeCurve { Constant, Grow, Shrink, Pulse }

    /// <summary>Efectos de superficie (no son partículas): recorren el panel entero o su marco.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum FxSurfaceKind { Sweep, FrameComet, Breath, Wave, Aurora, Lightning, Fog, Vignette }

    /// <summary>
    /// Una capa de partículas. Todo es DATO: el motor no sabe qué es «lluvia» o «constelación», solo aplica estas reglas.
    /// Combinando emisor + fuerzas + forma salen efectos muy distintos sin escribir código.
    /// </summary>
    public sealed class FxLayer
    {
        // ── Aspecto ──
        public FxShape Shape { get; set; } = FxShape.Dot;
        public List<string> Colors { get; set; } = new();          // vacío = paleta de la receta
        public double SizeMin { get; set; } = 2;
        public double SizeMax { get; set; } = 4;
        public FxSizeCurve SizeCurve { get; set; } = FxSizeCurve.Constant;
        public FxAlphaCurve AlphaCurve { get; set; } = FxAlphaCurve.FadeInOut;
        public double AlphaMin { get; set; } = 0.5;
        public double AlphaMax { get; set; } = 1.0;
        public bool Halo { get; set; }                              // resplandor suave detrás del punto
        public double LineWidth { get; set; } = 1.5;                // trazos, anillos, estelas
        public int Sides { get; set; } = 6;                         // Poly: lados
        public string Glyphs { get; set; } = "01";                  // Glyph: caracteres posibles
        public int Trail { get; set; }                              // longitud de la estela (0 = sin estela)
        public double LinkDistance { get; set; }                    // >0: une con líneas las partículas cercanas
        public double LinkAlpha { get; set; } = 0.5;
        public double GlowIntensity { get; set; } = 1.0;
        public double ColorCycleSpeed { get; set; }

        // ── Emisor ──
        public FxRegion Region { get; set; } = FxRegion.Area;
        public double Rate { get; set; } = 12;                      // partículas por segundo (densidad 1)
        public int Max { get; set; } = 60;
        public double LifeMin { get; set; } = 2;
        public double LifeMax { get; set; } = 4;
        public double SpeedMin { get; set; } = 10;
        public double SpeedMax { get; set; } = 30;
        public double Angle { get; set; } = 90;                     // grados; 0 = derecha, 90 = abajo
        public double Spread { get; set; } = 360;                   // apertura total del cono (grados)
        public bool Inward { get; set; }                            // dirección hacia el centro (ignora Angle)

        // ── Fuerzas ──
        public double Gravity { get; set; }                         // px/s², positivo = hacia abajo
        public double Drag { get; set; }                            // frenado por segundo
        public double Turbulence { get; set; }                      // campo de flujo (px/s²)
        public double TurbulenceScale { get; set; } = 0.012;
        public double Swirl { get; set; }                           // giro alrededor del centro (px/s²)
        public double CenterPull { get; set; }                      // atracción al centro (px/s², negativa = repulsión)
        public double WindResponse { get; set; } = 1.0;             // cuánto le afecta el viento del panel
        public double Curl { get; set; }                            // intensidad de un campo de flujo curvo (px/s²)
        public double SwayAmplitude { get; set; }                   // deriva lateral periódica (px/s)
        public double SwayFrequency { get; set; } = 1.0;            // ciclos/s
        public double Spin { get; set; }                            // giro propio (grados/s)
        public bool Wrap { get; set; }                              // reaparece por el lado contrario
        public bool Bounce { get; set; }                            // rebota en los bordes

        // ── Reacción al ratón ──
        public double Attract { get; set; }                         // + atrae, − repele (px/s² en el centro del radio)
        public double CursorRadius { get; set; } = 120;
        public double HoverBoost { get; set; } = 1.0;               // multiplicador de la emisión con el ratón encima
        public bool OnlyWhenHover { get; set; }                     // solo emite con el ratón encima
        public double BurstOnClick { get; set; }                    // ráfaga de N partículas al hacer clic en el panel
        public double ClickKillRadius { get; set; }                 // >0: un clic revienta (mata) las partículas a esta distancia

        // ── Capacidades de la tienda v2 (todas opcionales: valor por defecto = comportamiento anterior) ──
        public int TailLength { get; set; }                         // Glyph: caracteres de la columna que siguen a la cabeza (0 = un solo carácter)
        public double GridSnapX { get; set; }                       // >0: la X de nacimiento se ajusta al centro de una columna de este ancho (px)
        public int DeathLayer { get; set; } = -1;                   // capa donde nacen partículas cuando ésta muere (-1 = ninguna)
        public int DeathCount { get; set; }
        public int DeathLayer2 { get; set; } = -1;                  // segunda capa de muerte (p. ej. destello + chispas)
        public int DeathCount2 { get; set; }
        public bool DeathAtApex { get; set; }                       // muere al llegar al punto más alto de su trayectoria (cohetes)
        public bool KillAtFloor { get; set; }                       // muere al tocar el «suelo» del panel (con algo de profundidad): salpicaduras
        public bool KillAtCeiling { get; set; }                     // muere al llegar arriba: burbujas que estallan
        public double ApexMin { get; set; }                         // lanzamiento balístico: apogeo mínimo (fracción de la altura del panel)
        public double ApexMax { get; set; }                         // y máximo; solo con Gravity > 0
        public double Buoyancy { get; set; }                        // aceleración vertical periódica (px/s²): sube y baja como cera, o dibuja espirales
        public double BuoyancyPeriod { get; set; } = 12;            // periodo (s) de esa oscilación
        public double BeatPeriod { get; set; }                      // >0: emite latidos cada BeatPeriod s en lugar de usar Rate
        public double BeatGap { get; set; } = 0.3;                  // fracción del periodo hasta el segundo latido «dub» (0 = un solo latido)
        public int ShedLayer { get; set; } = -1;                    // capa donde cada partícula va soltando chispas mientras vive
        public double ShedRate { get; set; }                        // chispas por segundo y partícula
    }

    /// <summary>Efecto de superficie: barrido de luz, cometa que recorre el marco o respiración del borde.</summary>
    public sealed class FxSurface
    {
        public FxSurfaceKind Kind { get; set; } = FxSurfaceKind.Sweep;
        public string Color { get; set; } = "";                     // "" = primer color de la receta
        public double Speed { get; set; } = 1.0;
        public double Alpha { get; set; } = 0.35;
        public double Width { get; set; } = 2.0;                    // grosor (FrameComet / Breath)
        public double Frequency { get; set; } = 0.7;                // pulsos/s para Wave, Lightning y Aurora
        public double Amplitude { get; set; } = 24;                 // altura/intensidad espacial en DIP
        public int Segments { get; set; } = 18;                     // detalle de ondas y rayos (acotado)
        public bool ClickBolt { get; set; }                         // Lightning: cada clic en el panel dispara además un rayo hasta ese punto
    }

    /// <summary>
    /// Receta de un efecto: paleta + capas de partículas + efectos de superficie.
    /// Es el formato de los efectos propios (<c>.kuid</c> con «Layers», o <c>.kuidfx</c>) y de la tienda.
    /// LÓGICA PURA (sin WPF): se valida y acota con <see cref="Sanitize"/> para que un archivo ajeno nunca pueda colgar la app.
    /// </summary>
    public sealed class FxRecipe
    {
        public const int MaxLayers = 6;
        public const int MaxSurfaces = 3;
        public const int MaxPerLayer = 120;
        public const int MaxTotal = 300;

        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public List<string> Colors { get; set; } = new();
        public List<FxLayer> Layers { get; set; } = new();
        public List<FxSurface> Surfaces { get; set; } = new();
        public bool BehindIcons { get; set; }                       // dibujar detrás de los iconos (fondos)
        public double Wind { get; set; }                            // viento horizontal aplicado a las capas
        public int Fps { get; set; } = 30;                          // 30 o 60: ritmo de dibujo
        public double Warmup { get; set; } = 3;                     // segundos simulados al arrancar para que no empiece vacío

        private static double C(double v, double min, double max, double def) =>
            double.IsNaN(v) || double.IsInfinity(v) ? def : Math.Clamp(v, min, max);

        /// <summary>Acota todos los valores a rangos seguros y descarta lo inválido. Devuelve la propia receta.</summary>
        public FxRecipe Sanitize()
        {
            Id ??= ""; Name ??= ""; Description ??= "";
            Colors = CleanColors(Colors);
            Layers ??= new List<FxLayer>();
            Surfaces ??= new List<FxSurface>();
            if (Layers.Count > MaxLayers) Layers.RemoveRange(MaxLayers, Layers.Count - MaxLayers);
            if (Surfaces.Count > MaxSurfaces) Surfaces.RemoveRange(MaxSurfaces, Surfaces.Count - MaxSurfaces);
            Layers.RemoveAll(l => l == null);
            Surfaces.RemoveAll(s => s == null);

            Fps = Fps >= 60 ? 60 : 30;
            Wind = C(Wind, -1, 1, 0);
            Warmup = C(Warmup, 0, 8, 3);

            int budget = MaxTotal;
            foreach (var l in Layers)
            {
                l.Colors = CleanColors(l.Colors);
                l.SizeMin = C(l.SizeMin, 0.3, 80, 2);
                l.SizeMax = C(l.SizeMax, l.SizeMin, 120, Math.Max(l.SizeMin, 4));
                l.AlphaMin = C(l.AlphaMin, 0, 1, 0.5);
                l.AlphaMax = C(l.AlphaMax, l.AlphaMin, 1, 1);
                l.LineWidth = C(l.LineWidth, 0.3, 8, 1.5);
                l.Sides = Math.Clamp(l.Sides, 3, 12);
                l.Glyphs = string.IsNullOrEmpty(l.Glyphs) ? "01" : (l.Glyphs.Length > 32 ? l.Glyphs.Substring(0, 32) : l.Glyphs);
                l.Trail = Math.Clamp(l.Trail, 0, 14);
                l.LinkDistance = C(l.LinkDistance, 0, 200, 0);
                l.LinkAlpha = C(l.LinkAlpha, 0, 1, 0.5);
                l.GlowIntensity = C(l.GlowIntensity, 0, 8, 1);
                l.ColorCycleSpeed = C(l.ColorCycleSpeed, 0, 20, 0);

                if (!Enum.IsDefined(l.Shape)) l.Shape = FxShape.Dot;
                if (!Enum.IsDefined(l.Region)) l.Region = FxRegion.Area;
                if (!Enum.IsDefined(l.SizeCurve)) l.SizeCurve = FxSizeCurve.Constant;
                if (!Enum.IsDefined(l.AlphaCurve)) l.AlphaCurve = FxAlphaCurve.FadeInOut;

                l.Rate = C(l.Rate, 0, 400, 12);
                l.Max = Math.Clamp(l.Max, 0, MaxPerLayer);
                l.Max = Math.Min(l.Max, Math.Max(0, budget));
                budget -= l.Max;
                l.LifeMin = C(l.LifeMin, 0.1, 60, 2);
                l.LifeMax = C(l.LifeMax, l.LifeMin, 120, Math.Max(l.LifeMin, 4));
                l.SpeedMin = C(l.SpeedMin, 0, 1200, 10);
                l.SpeedMax = C(l.SpeedMax, l.SpeedMin, 1500, Math.Max(l.SpeedMin, 30));
                l.Angle = C(l.Angle, -720, 720, 90);
                l.Spread = C(l.Spread, 0, 360, 360);

                l.Gravity = C(l.Gravity, -800, 800, 0);
                l.Drag = C(l.Drag, 0, 8, 0);
                l.Turbulence = C(l.Turbulence, 0, 600, 0);
                l.TurbulenceScale = C(l.TurbulenceScale, 0.001, 0.1, 0.012);
                l.Swirl = C(l.Swirl, -600, 600, 0);
                l.CenterPull = C(l.CenterPull, -600, 600, 0);
                l.WindResponse = C(l.WindResponse, 0, 4, 1);
                l.Curl = C(l.Curl, 0, 600, 0);
                l.SwayAmplitude = C(l.SwayAmplitude, 0, 600, 0);
                l.SwayFrequency = C(l.SwayFrequency, 0, 12, 1);
                l.Spin = C(l.Spin, -1440, 1440, 0);

                l.Attract = C(l.Attract, -2000, 2000, 0);
                l.CursorRadius = C(l.CursorRadius, 10, 600, 120);
                l.HoverBoost = C(l.HoverBoost, 0, 10, 1);
                l.BurstOnClick = C(l.BurstOnClick, 0, 80, 0);
                l.ClickKillRadius = C(l.ClickKillRadius, 0, 120, 0);

                l.TailLength = Math.Clamp(l.TailLength, 0, 24);
                l.GridSnapX = C(l.GridSnapX, 0, 80, 0);
                l.DeathLayer = Math.Clamp(l.DeathLayer, -1, MaxLayers - 1);
                l.DeathLayer2 = Math.Clamp(l.DeathLayer2, -1, MaxLayers - 1);
                l.DeathCount = Math.Clamp(l.DeathCount, 0, 60);
                l.DeathCount2 = Math.Clamp(l.DeathCount2, 0, 60);
                l.ShedLayer = Math.Clamp(l.ShedLayer, -1, MaxLayers - 1);
                l.ShedRate = C(l.ShedRate, 0, 60, 0);
                l.ApexMin = C(l.ApexMin, 0, 1, 0);
                l.ApexMax = C(l.ApexMax, l.ApexMin, 1, l.ApexMin);
                l.Buoyancy = C(l.Buoyancy, 0, 300, 0);
                l.BuoyancyPeriod = C(l.BuoyancyPeriod, 1, 60, 12);
                l.BeatPeriod = C(l.BeatPeriod, 0, 10, 0);
                l.BeatGap = C(l.BeatGap, 0, 0.9, 0.3);
            }

            foreach (var s in Surfaces)
            {
                if (!Enum.IsDefined(s.Kind)) s.Kind = FxSurfaceKind.Sweep;
                s.Color = string.IsNullOrWhiteSpace(s.Color) ? "" : FxValueRules.NormalizeColor(s.Color);
                s.Speed = C(s.Speed, 0.1, 4, 1);
                s.Alpha = C(s.Alpha, 0.02, 1, 0.35);
                s.Width = C(s.Width, 0.5, 8, 2);
                s.Frequency = C(s.Frequency, 0.05, 8, 0.7);
                s.Amplitude = C(s.Amplitude, 0, 500, 24);
                s.Segments = Math.Clamp(s.Segments, 4, 64);
            }
            return this;
        }

        private static List<string> CleanColors(List<string>? list)
        {
            var res = new List<string>();
            if (list == null) return res;
            foreach (var c in list)
            {
                string n = FxValueRules.NormalizeColor(c);
                if (n.Length > 0 && res.Count < 8) res.Add(n);
            }
            return res;
        }

        /// <summary>¿Este JSON es una receta (tiene «Layers» o «Surfaces») y no un mod antiguo de brillo/partículas?</summary>
        public static bool LooksLikeRecipe(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                var o = JObject.Parse(json);
                return o.ContainsKey("Layers") || o.ContainsKey("Surfaces");
            }
            catch { return false; }
        }

        public static bool TryParse(string? json, out FxRecipe recipe, out string error)
        {
            recipe = new FxRecipe();
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(json)) { error = "Archivo vacío."; return false; }
            try
            {
                var r = JsonConvert.DeserializeObject<FxRecipe>(json!);
                if (r == null) { error = "No se pudo leer la receta."; return false; }
                r.Sanitize();
                if (r.Layers.Count == 0 && r.Surfaces.Count == 0) { error = "La receta no tiene capas ni efectos de superficie."; return false; }
                recipe = r;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public string ToJson() => JsonConvert.SerializeObject(this, Formatting.Indented);
    }
}
