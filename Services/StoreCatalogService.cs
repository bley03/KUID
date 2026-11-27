using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace KUID.Services
{
    /// <summary>De dónde salió el catálogo que se está mostrando.</summary>
    public enum StoreCatalogSource { BuiltIn, Cache, Remote }

    public sealed record StoreCatalogResult(IReadOnlyList<StoreItem> Items, StoreCatalogSource Source, int Skipped);

    /// <summary>
    /// Lee y VALIDA un <c>store.json</c>. Lo que llega de internet nunca se confía: cada artículo se reconstruye desde
    /// campos comprobados (id seguro, tipo conocido, color normalizado, velocidad/densidad acotadas), así que el JSON
    /// remoto no puede inyectar contenido arbitrario en los .kuid. LÓGICA PURA (sin WPF ni red).
    /// Formato: { "schema": 1, "items": [ { "id", "name", "description", "price", "type", "color", "speed", "density", "isNew" } ] }
    /// </summary>
    public static class StoreCatalogParser
    {
        public const int SupportedSchema = 1;
        public const int MaxItems = 200;
        public const int MaxNameLength = 40;
        public const int MaxDescriptionLength = 160;

        /// <summary>
        /// true si hay al menos un artículo válido. Los artículos inválidos se descartan (y cuentan en <paramref name="skipped"/>)
        /// sin tumbar el resto del catálogo.
        /// </summary>
        public static bool TryParse(string? json, out IReadOnlyList<StoreItem> items, out int skipped, out string error)
        {
            items = Array.Empty<StoreItem>();
            skipped = 0;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json)) { error = "Catálogo vacío."; return false; }
            if (json[0] == '\uFEFF') json = json.Substring(1);

            try
            {
                var options = new JsonDocumentOptions
                {
                    MaxDepth = 8,
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip
                };
                using JsonDocument doc = JsonDocument.Parse(json, options);
                JsonElement root = doc.RootElement;

                if (root.ValueKind != JsonValueKind.Object) { error = "El catálogo debe ser un objeto JSON."; return false; }

                if (root.TryGetProperty("schema", out JsonElement schema))
                {
                    if (schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int version) || version != SupportedSchema)
                    {
                        error = "Versión de catálogo no compatible con esta versión de KUID.";
                        return false;
                    }
                }

                if (!root.TryGetProperty("items", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
                {
                    error = "Falta la lista «items».";
                    return false;
                }

                var list = new List<StoreItem>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonElement element in array.EnumerateArray())
                {
                    if (list.Count >= MaxItems) { skipped++; continue; }
                    StoreItem? item = ParseItem(element);
                    if (item != null && seen.Add(item.Id)) list.Add(item);
                    else skipped++;
                }

                if (list.Count == 0) { error = "El catálogo no tiene artículos válidos."; return false; }
                items = list;
                return true;
            }
            catch (JsonException ex)
            {
                error = "JSON no válido: " + ex.Message;
                return false;
            }
        }

        private static StoreItem? ParseItem(JsonElement el)
        {
            if (el.ValueKind != JsonValueKind.Object) return null;

            string? id = Str(el, "id");
            if (!StoreCatalog.IsValidId(id)) return null;

            string name = Clean(Str(el, "name"), MaxNameLength);
            if (name.Length == 0) return null;
            string description = Clean(Str(el, "description"), MaxDescriptionLength);

            if (!TryNum(el, "price", 0.0, out double price) || price < 0) return null;

            string? type = Str(el, "type");
            if (!AnimationThemes.TryParseTypeName(type, out ParticleKind kind)) return null;
            string canonicalType = type!.Trim().ToLowerInvariant();   // TryParseTypeName ya garantizó que es un nombre conocido

            string color = AnimationThemes.NormalizeColor(Str(el, "color"));
            if (color.Length == 0) color = AnimationThemes.DefaultColor(kind);

            if (!TryNum(el, "speed", 1.0, out double speed)) return null;
            if (!TryNum(el, "density", 1.0, out double density)) return null;
            speed = AnimationThemes.ClampSpeed(speed);
            density = Math.Max(0.1, AnimationThemes.ClampDensity(density));   // densidad 0 = efecto invisible: no tiene sentido venderlo

            bool isNew = el.TryGetProperty("isNew", out JsonElement n) && n.ValueKind == JsonValueKind.True;

            return new StoreItem(id!, name, description, price, canonicalType, color, speed, density, isNew);
        }

        private static string? Str(JsonElement el, string property) =>
            el.TryGetProperty(property, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        /// <summary>Número opcional: ausente → valor por defecto (true); presente pero no numérico/finito → false.</summary>
        private static bool TryNum(JsonElement el, string property, double fallback, out double value)
        {
            value = fallback;
            if (!el.TryGetProperty(property, out JsonElement v)) return true;
            if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out double d) || double.IsNaN(d) || double.IsInfinity(d)) return false;
            value = d;
            return true;
        }

        /// <summary>Quita caracteres de control, recorta y limita la longitud.</summary>
        private static string Clean(string? s, int max)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            string cleaned = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
            return cleaned.Length > max ? cleaned.Substring(0, max).TrimEnd() : cleaned;
        }
    }

    /// <summary>
    /// Obtiene el catálogo: primero internet; si falla, la última copia buena guardada; si tampoco hay, el catálogo
    /// incluido en la app. Solo https, con tiempo y tamaño máximos. Nunca lanza por problemas de red.
    /// </summary>
    public static class StoreCatalogService
    {
        /// <summary>
        /// Release fija «catalogo» (marcada como pre-release para que no robe el puesto de «latest» a las actualizaciones).
        /// Para añadir efectos basta con reemplazar ahí el archivo store.json: no hace falta publicar una versión nueva.
        /// </summary>
        public const string CatalogUrl = "https://github.com/bley03/KUID/releases/download/catalogo/store.json";

        public const int MaxBytes = 256 * 1024;
        public const string CacheFileName = "catalog.json";
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

        private static readonly Lazy<HttpClient> SharedClient = new Lazy<HttpClient>(() =>
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("KUID-Store/1.0");
            return client;
        });

        public static Task<StoreCatalogResult> LoadAsync(string cacheFolder, CancellationToken ct = default) =>
            LoadAsync(CatalogUrl, cacheFolder, SharedClient.Value, ct);

        /// <summary>Solo lanza <see cref="OperationCanceledException"/> si el que llama cancela; cualquier otro fallo cae al caché o al catálogo incluido.</summary>
        public static async Task<StoreCatalogResult> LoadAsync(string url, string cacheFolder, HttpClient client, CancellationToken ct = default)
        {
            try
            {
                string? text = await DownloadAsync(url, client, ct).ConfigureAwait(false);
                if (text != null && StoreCatalogParser.TryParse(text, out IReadOnlyList<StoreItem> items, out int skipped, out _))
                {
                    TryWriteCache(cacheFolder, text);
                    return new StoreCatalogResult(items, StoreCatalogSource.Remote, skipped);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { /* sin red, tiempo agotado o servidor caído: se usa el caché */ }

            StoreCatalogResult? cached = ReadCache(cacheFolder);
            return cached ?? new StoreCatalogResult(StoreCatalog.Items, StoreCatalogSource.BuiltIn, 0);
        }

        private static async Task<string?> DownloadAsync(string url, HttpClient client, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps) return null;

            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(Timeout);

            using HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            if (response.Content.Headers.ContentLength is long declared && declared > MaxBytes) return null;

            using Stream stream = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(chunk, 0, chunk.Length, limit.Token).ConfigureAwait(false)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxBytes) return null;
            }
            return Encoding.UTF8.GetString(buffer.ToArray());
        }

        private static void TryWriteCache(string cacheFolder, string text)
        {
            try
            {
                Directory.CreateDirectory(cacheFolder);
                string dest = Path.Combine(cacheFolder, CacheFileName);
                string tmp = dest + ".tmp";
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                File.Move(tmp, dest, overwrite: true);
            }
            catch { /* el caché es opcional */ }
        }

        private static StoreCatalogResult? ReadCache(string cacheFolder)
        {
            try
            {
                string path = Path.Combine(cacheFolder, CacheFileName);
                if (!File.Exists(path) || new FileInfo(path).Length > MaxBytes) return null;
                if (StoreCatalogParser.TryParse(File.ReadAllText(path), out IReadOnlyList<StoreItem> items, out int skipped, out _))
                    return new StoreCatalogResult(items, StoreCatalogSource.Cache, skipped);
            }
            catch { /* caché ilegible: se ignora */ }
            return null;
        }
    }
}
