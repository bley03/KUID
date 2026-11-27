using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace KUID.Services
{
    /// <summary>
    /// Artículo de la tienda. De momento todos son efectos de partículas gratuitos que se instalan como un mod
    /// <c>.kuid</c> en la carpeta Mods (el motor de mods ya existente los muestra como un tema más).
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
        bool IsNew = false)
    {
        public bool IsFree => Price <= 0;

        /// <summary>Contenido JSON del archivo .kuid (formato de mod de partículas).</summary>
        public string ModJson =>
            "{\r\n" +
            $"  \"Type\": \"{Type}\",\r\n" +
            $"  \"Color\": \"{Color}\",\r\n" +
            $"  \"ParticleSpeed\": {Num(Speed)},\r\n" +
            $"  \"ParticleDensity\": {Num(Density)}\r\n" +
            "}";

        private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }

    /// <summary>Catálogo de la tienda y operaciones de instalar / quitar. LÓGICA PURA (sin WPF): recibe la carpeta Mods.</summary>
    public static class StoreCatalog
    {
        /// <summary>Prefijo de los archivos instalados desde la tienda; así no se pisan los mods propios del usuario.</summary>
        public const string FilePrefix = "tienda_";

        public static IReadOnlyList<StoreItem> Items { get; } = new[]
        {
            new StoreItem("aurora_rosa",         "Aurora rosa",          "Cortinas de aurora en tonos rosados.",           0, "aurora",    "#FF6EC7", 0.8, 1.0),
            new StoreItem("aurora_violeta",      "Aurora violeta",       "Aurora boreal con matiz violeta.",               0, "aurora",    "#A78BFA", 0.9, 1.0),
            new StoreItem("lluvia_matrix",       "Lluvia Matrix",        "Lluvia verde rápida y densa.",                   0, "rain",      "#00FF66", 1.6, 1.3),
            new StoreItem("lluvia_carmesi",      "Lluvia carmesí",       "Gotas rojas sobre el panel.",                    0, "rain",      "#FF3B5C", 1.0, 1.0),
            new StoreItem("nieve_azul",          "Nieve azul",           "Copos azul hielo, muy suaves.",                  0, "snow",      "#BFE3FF", 0.7, 1.0),
            new StoreItem("brasas_azules",       "Brasas azules",        "Brasas flotantes de fuego frío.",                0, "embers",    "#3DA9FF", 1.1, 1.0),
            new StoreItem("luciernagas_doradas", "Luciérnagas doradas",  "Luces cálidas que deambulan.",                   0, "fireflies", "#FFD66B", 1.0, 1.4),
            new StoreItem("burbujas_menta",      "Burbujas menta",       "Burbujas verde agua que suben despacio.",        0, "bubbles",   "#7DFFD9", 0.9, 1.0),
            new StoreItem("meteoros_cian",       "Meteoros cian",        "Estrellas fugaces azul eléctrico.",              0, "meteors",   "#6FFBFF", 1.4, 1.0),
            new StoreItem("petalos_dorados",     "Pétalos dorados",      "Pétalos de otoño cayendo.",                      0, "petals",    "#FFD27A", 1.0, 1.0),
            new StoreItem("orbes_ambar",         "Orbes ámbar",          "Luces desenfocadas color ámbar.",                0, "bokeh",     "#FFB347", 0.8, 1.0),
            new StoreItem("niebla_violeta",      "Niebla violeta",       "Niebla lenta con tinte violeta.",                0, "fog",       "#B79CFF", 0.7, 1.0),
        };

        public static StoreItem? Find(string? id) =>
            string.IsNullOrWhiteSpace(id) ? null : Items.FirstOrDefault(i => i.Id == id);

        /// <summary>Solo minúsculas, dígitos y guion bajo: nunca puede escapar de la carpeta Mods.</summary>
        public static bool IsValidId(string? id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            foreach (char c in id)
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')) return false;
            return true;
        }

        /// <summary>«aurora_rosa» → «tienda_aurora_rosa.kuid».</summary>
        public static string FileNameFor(StoreItem item) => FilePrefix + item.Id + ".kuid";

        public static bool IsInstalled(StoreItem item, string modsFolder) =>
            IsValidId(item.Id) && File.Exists(Path.Combine(modsFolder, FileNameFor(item)));

        /// <summary>
        /// ¿Está instalado pero con contenido distinto al del catálogo actual? (el autor retocó color, velocidad…).
        /// Instalar de nuevo lo deja al día.
        /// </summary>
        public static bool IsOutdated(StoreItem item, string modsFolder)
        {
            if (!IsInstalled(item, modsFolder)) return false;
            try
            {
                string onDisk = File.ReadAllText(Path.Combine(modsFolder, FileNameFor(item)));
                return Normalize(onDisk) != Normalize(item.ModJson);
            }
            catch { return false; }
        }

        private static string Normalize(string s) => s.Replace("\r\n", "\n").Trim();

        /// <summary>Escribe el .kuid (de forma atómica). Devuelve false y el motivo en <paramref name="error"/> si falla.</summary>
        public static bool Install(StoreItem item, string modsFolder, out string error)
        {
            error = string.Empty;
            if (!IsValidId(item.Id)) { error = "Identificador de artículo no válido."; return false; }
            if (string.IsNullOrWhiteSpace(modsFolder)) { error = "Carpeta de mods no válida."; return false; }
            if (!item.IsFree) { error = "Este artículo no es gratuito."; return false; }

            string tmp = string.Empty;
            try
            {
                Directory.CreateDirectory(modsFolder);
                string dest = Path.Combine(modsFolder, FileNameFor(item));
                tmp = dest + ".tmp";
                File.WriteAllText(tmp, item.ModJson, new UTF8Encoding(false));
                File.Move(tmp, dest, overwrite: true);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try { if (tmp.Length > 0 && File.Exists(tmp)) File.Delete(tmp); } catch { /* limpieza best-effort */ }
                return false;
            }
        }

        /// <summary>Borra el .kuid. Devuelve true si tras la llamada ya no está instalado (también si no lo estaba).</summary>
        public static bool Uninstall(StoreItem item, string modsFolder)
        {
            if (!IsValidId(item.Id) || string.IsNullOrWhiteSpace(modsFolder)) return false;
            try
            {
                string path = Path.Combine(modsFolder, FileNameFor(item));
                if (File.Exists(path)) File.Delete(path);
                return !File.Exists(path);
            }
            catch { return false; }
        }
    }
}
