using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace KUID.Services
{
    /// <summary>
    /// Artículo de la tienda. De momento todos son efectos gratuitos. Se instalan en <see cref="StoreState"/>
    /// (store.json), no como mods: la carpeta Mods no interviene.
    /// <see cref="Price"/> vale 0 mientras la tienda sea gratuita; queda listo para cobrar más adelante.
    /// </summary>
    public sealed record StoreItem(
        string Id,
        string Name,
        string Description,
        double Price,
        string Type,
        string Color,
        double Speed = 1.0,
        double Density = 1.0,
        string? RecipeId = null)
    {
        public bool IsFree => Price <= 0;

        /// <summary>true si es un efecto del motor nuevo (receta con capas); false si es un mod de partículas clásico.</summary>
        public bool IsRecipe => !string.IsNullOrEmpty(RecipeId);

        /// <summary>Definición JSON del efecto (receta completa o formato clásico de partículas). La tienda ya no la escribe en disco.</summary>
        public string ModJson => IsRecipe ? KUID.Services.Fx.FxStoreRecipes.Json(RecipeId) : LegacyJson;

        private string LegacyJson =>
            "{\r\n" +
            $"  \"Type\": \"{Type}\",\r\n" +
            $"  \"Color\": \"{Color}\",\r\n" +
            $"  \"ParticleSpeed\": {Num(Speed)},\r\n" +
            $"  \"ParticleDensity\": {Num(Density)}\r\n" +
            "}";

        private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }

    /// <summary>Catálogo de la tienda y operaciones de instalar / quitar. LÓGICA PURA (sin WPF): el estado va en <see cref="StoreState"/>.</summary>
    public static class StoreCatalog
    {
        /// <summary>Prefijo de los «tienda_*.kuid» que dejaban las versiones anteriores en Mods (solo se usa para migrarlos).</summary>
        public const string FilePrefix = "tienda_";

        /// <summary>Efectos exclusivos del motor nuevo (recetas con capas, ratón y efectos de superficie).</summary>
        public static IReadOnlyList<StoreItem> RecipeItems { get; } = new[]
        {
            new StoreItem("tormenta",            "Tormenta eléctrica",   "Lluvia oblicua en capas de profundidad, gotas que salpican y relámpagos ramificados. Un clic dispara un rayo extra.", 0, "recipe", "#9CC4FF", RecipeId: "tormenta"),
            new StoreItem("hojas_otono",         "Hojas de otoño",       "Hojas ámbar y óxido con nervadura que caen en zigzag y se apartan físicamente de tu cursor.",   0, "recipe", "#F59E0B", RecipeId: "hojas_otono"),
            new StoreItem("latido",              "Latido",               "Pulso doble «lub-dub» con ondas que se desvanecen y un núcleo que late. Un clic acelera el corazón.",     0, "recipe", "#FF4D6D", RecipeId: "latido"),
            new StoreItem("lampara_lava",        "Lámpara de lava",      "Cera cálida que sube, se deforma, se funde con sus vecinas y baja con calma.",       0, "recipe", "#F97316", RecipeId: "lampara_lava"),
            new StoreItem("escarcha",            "Escarcha",             "Cristales de hielo facetados que giran despacio, polvo helado y un aliento frío en los bordes.", 0, "recipe", "#BAE6FD", RecipeId: "escarcha"),
            new StoreItem("fuegos_artificiales", "Fuegos artificiales",  "Cohetes con estela que estallan en ráfagas de chispas. Un clic lanza una explosión justo ahí.",     0, "recipe", "#FFD93D", RecipeId: "fuegos_artificiales"),
        };

        /// <summary>Artículos que se muestran en la tienda. Las variantes históricas se conservan como aliases de compatibilidad.</summary>
        public static IReadOnlyList<StoreItem> AllItems => _all ??= RecipeItems.Concat(Items).ToArray();
        private static IReadOnlyList<StoreItem>? _all;

        private static readonly IReadOnlyList<StoreItem> LegacyAliases = new[]
        {
            // Ya no se muestra por separado: el usuario puede personalizar la paleta de Aurora.
            // Se conserva el ID y el registro para instalaciones/archivos de tienda existentes.
            new StoreItem("aurora_violeta", "Aurora violeta", "Variante histórica de Aurora; ahora se personaliza desde Aurora.", 0, "aurora", "#A78BFA", 0.9, 1.0)
        };

        public static IReadOnlyList<StoreItem> Items { get; } = new[]
        {
            new StoreItem("aurora_rosa",         "Aurora rosa",          "Cortinas de luz superpuestas en magenta, rosa neón y violeta, con rayos y brillo atmosférico.",           0, "aurora",    "#FF6EC7", 0.8, 1.0),
            new StoreItem("lluvia_matrix",       "Lluvia Matrix",        "Columnas de glifos con cabeza brillante y rastro que se desvanece, sin saturar la vista.",                   0, "rain",      "#00FF66", 1.6, 1.3),
            new StoreItem("lluvia_carmesi",      "Lluvia carmesí",       "Trazos carmesí con cabeza luminosa que salpican destellos al llegar abajo.",                    0, "rain",      "#FF3B5C", 1.0, 1.0),
            new StoreItem("nieve_azul",          "Nieve azul",           "Copos azul hielo de varios tamaños, con profundidad de campo y deriva suave de viento.",                  0, "snow",      "#BFE3FF", 0.7, 1.0),
            new StoreItem("brasas_azules",       "Brasas azules",        "Chispas de fuego frío azul y cian que suben con turbulencia, parpadean y dejan rastro.",                0, "embers",    "#3DA9FF", 1.1, 1.0),
            new StoreItem("luciernagas_doradas", "Luciérnagas doradas",  "Luces doradas que flotan en trayectorias curvas y se encienden y apagan con halo suave.",                   0, "fireflies", "#FFD66B", 1.0, 1.4),
            new StoreItem("burbujas_menta",      "Burbujas menta",       "Burbujas con aro y reflejo que suben oscilando y estallan arriba o al hacer clic en ellas.",        0, "bubbles",   "#7DFFD9", 0.9, 1.0),
            new StoreItem("meteoros_cian",       "Meteoros cian",        "Estrellas fugaces cian en diagonal con cabeza brillante, estela larga y chispas detrás.",              0, "meteors",   "#6FFBFF", 1.4, 1.0),
            new StoreItem("petalos_dorados",     "Pétalos dorados",      "Pétalos finos de champán que se mecen en espiral y giran ligeramente al caer.",                      0, "petals",    "#FFD27A", 1.0, 1.0),
            new StoreItem("orbes_ambar",         "Orbes ámbar",          "Esferas de luz ámbar desenfocadas que respiran despacio en distintas profundidades.",                0, "bokeh",     "#FFB347", 0.8, 1.0),
            new StoreItem("niebla_violeta",      "Niebla violeta",       "Capas amplias de niebla violeta y lila que envuelven el panel con movimiento orgánico.",                0, "fog",       "#B79CFF", 0.7, 1.0),
        };

        // ── Categorías de la tienda ───────────────────────────────────────────

        public const string CategoryNature = "Clima & Naturaleza";
        public const string CategoryEnergy = "Energía & Neón";
        public const string CategoryAtmosphere = "Atmósfera & Luz";
        public const string CategoryInteractive = "Interactivos";

        /// <summary>Categorías que muestra la tienda como chips de filtro (además de «Todos»).</summary>
        public static IReadOnlyList<string> Categories { get; } = new[] { CategoryNature, CategoryEnergy, CategoryAtmosphere, CategoryInteractive };

        private static readonly Dictionary<string, string> CategoryById = new(StringComparer.Ordinal)
        {
            ["tormenta"] = CategoryNature, ["hojas_otono"] = CategoryNature, ["escarcha"] = CategoryNature,
            ["lluvia_carmesi"] = CategoryNature, ["nieve_azul"] = CategoryNature, ["burbujas_menta"] = CategoryNature,
            ["petalos_dorados"] = CategoryNature,
            ["latido"] = CategoryEnergy, ["fuegos_artificiales"] = CategoryEnergy, ["lluvia_matrix"] = CategoryEnergy,
            ["brasas_azules"] = CategoryEnergy, ["meteoros_cian"] = CategoryEnergy,
            ["lampara_lava"] = CategoryAtmosphere, ["aurora_rosa"] = CategoryAtmosphere, ["luciernagas_doradas"] = CategoryAtmosphere,
            ["orbes_ambar"] = CategoryAtmosphere, ["niebla_violeta"] = CategoryAtmosphere,
        };

        /// <summary>Efectos que reaccionan al cursor o al clic (además de su categoría principal).</summary>
        private static readonly HashSet<string> InteractiveIds = new(StringComparer.Ordinal)
        {
            "tormenta", "hojas_otono", "latido", "escarcha", "fuegos_artificiales", "burbujas_menta"
        };

        /// <summary>Categoría principal de un artículo (Atmósfera si no está catalogado).</summary>
        public static string CategoryOf(StoreItem item) =>
            CategoryById.TryGetValue(item.Id, out string? c) ? c : CategoryAtmosphere;

        public static bool IsInteractive(StoreItem item) => InteractiveIds.Contains(item.Id);

        /// <summary>true si el artículo pertenece al filtro (la categoría «Interactivos» es transversal).</summary>
        public static bool MatchesCategory(StoreItem item, string? category) =>
            string.IsNullOrEmpty(category) || (category == CategoryInteractive ? IsInteractive(item) : CategoryOf(item) == category);

        public static StoreItem? Find(string? id) =>
            string.IsNullOrWhiteSpace(id) ? null : AllItems.FirstOrDefault(i => i.Id == id)
                ?? LegacyAliases.FirstOrDefault(i => i.Id == id);

        /// <summary>Solo minúsculas, dígitos y guion bajo: un id nunca puede formar una ruta.</summary>
        public static bool IsValidId(string? id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            foreach (char c in id)
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')) return false;
            return true;
        }

        // ── Estado instalado (independiente de la carpeta Mods) ────────────────

        public static bool IsInstalled(StoreItem item) => IsInstalled(item, StoreState.Default);

        public static bool IsInstalled(StoreItem item, StoreState state) =>
            IsValidId(item.Id) && state.IsInstalled(item.Id);

        public static bool Install(StoreItem item, out string error) => Install(item, StoreState.Default, out error);

        /// <summary>Marca el artículo como instalado en <paramref name="state"/>. No escribe nada en la carpeta Mods.</summary>
        public static bool Install(StoreItem item, StoreState state, out string error)
        {
            error = string.Empty;
            if (!IsValidId(item.Id)) { error = "Identificador de artículo no válido."; return false; }
            if (!item.IsFree) { error = "Este artículo no es gratuito."; return false; }
            return state.Install(item.Id, out error);
        }

        public static bool Uninstall(StoreItem item) => Uninstall(item, StoreState.Default);

        /// <summary>Quita el artículo. Devuelve true si tras la llamada ya no está instalado (también si no lo estaba).</summary>
        public static bool Uninstall(StoreItem item, StoreState state) =>
            IsValidId(item.Id) && state.Uninstall(item.Id);

        // ── Disponibilidad en Temas ───────────────────────────────────────────

        /// <summary>
        /// Si el tema pertenece a un artículo de la tienda («fxr-&lt;id&gt;» o el antiguo «tienda_&lt;id&gt;»), devuelve su id.
        /// Los efectos básicos (fx-*, clásicos y los fxr- incluidos) no son de la tienda.
        /// </summary>
        public static bool TryGetStoreIdFromTheme(string? theme, out string storeId)
        {
            storeId = string.Empty;
            if (string.IsNullOrWhiteSpace(theme)) return false;
            string t = theme.Trim();
            string id = string.Empty;
            if (t.StartsWith(KUID.Services.Fx.FxLibrary.ThemePrefix, StringComparison.Ordinal))
                id = t.Substring(KUID.Services.Fx.FxLibrary.ThemePrefix.Length);
            else if (t.StartsWith(FilePrefix, StringComparison.Ordinal))
                id = t.Substring(FilePrefix.Length);
            if (id == "aurora_violeta") id = "aurora_rosa";
            if (id.Length == 0 || !IsValidId(id)) return false;
            StoreItem? item = AllItems.FirstOrDefault(i => i.Id == id);
            if (item == null) return false;
            storeId = item.Id;
            return true;
        }

        /// <summary>true si el usuario puede elegir ese tema: es básico, o es de la tienda y lo tiene instalado.</summary>
        public static bool IsThemeAvailable(string? theme) => IsThemeAvailable(theme, StoreState.Default);

        public static bool IsThemeAvailable(string? theme, StoreState state) =>
            !TryGetStoreIdFromTheme(theme, out string id) || state.IsInstalled(id);

        /// <summary>
        /// Marca como instalados los efectos de la tienda que algún panel ya está usando (mientras todo sea gratis).
        /// Así, al actualizar, un panel que ya tenía un efecto no lo pierde del selector de Temas.
        /// </summary>
        public static int InstallThemesInUse(IEnumerable<string?> themes, StoreState state)
        {
            int added = 0;
            foreach (string? theme in themes)
                if (TryGetStoreIdFromTheme(theme, out string id) && !state.IsInstalled(id) && state.Install(id, out _))
                    added++;
            return added;
        }

        // ── Migración desde la versión que instalaba como mods ────────────────

        /// <summary>
        /// Las versiones anteriores instalaban cada artículo como «tienda_&lt;id&gt;.kuid» en Mods. Importa esos archivos al
        /// estado de la tienda y los retira de la carpeta (solo si quedaron guardados). No toca ningún otro archivo.
        /// Devuelve cuántos importó.
        /// </summary>
        public static int MigrateLegacyModFiles(string? modsFolder, StoreState state)
        {
            int migrated = 0;
            try
            {
                if (string.IsNullOrWhiteSpace(modsFolder) || !Directory.Exists(modsFolder)) return 0;
                foreach (string file in Directory.GetFiles(modsFolder, FilePrefix + "*.kuid"))
                {
                    string id = Path.GetFileNameWithoutExtension(file).Substring(FilePrefix.Length);
                    if (id == "aurora_violeta") id = "aurora_rosa";
                    if (!IsValidId(id) || !AllItems.Any(i => i.Id == id)) continue;   // no es de la tienda: se deja
                    if (!state.IsInstalled(id) && !state.Install(id, out _)) continue; // no se pudo guardar: se deja el archivo
                    try { File.Delete(file); migrated++; }
                    catch { /* el artículo ya quedó importado; el archivo sobrante no molesta */ }
                }
            }
            catch { /* carpeta inaccesible: se reintenta en el próximo arranque */ }
            return migrated;
        }
    }
}
