using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using KUID.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace KUID.Services
{
    /// <summary>
    /// Toda la E/S de disco del layout, los grupos de pestañas y los ajustes.
    /// Datos en %AppData%\KUID\.
    ///
    /// Garantías:
    ///  • Escritura atómica: temporal → flush a disco → releer y validar → reemplazar.
    ///  • El último respaldo bueno (.bak) nunca se pisa con un archivo dañado; el dañado se
    ///    conserva como *.corrupt-* para poder inspeccionarlo.
    ///  • Layout y grupos se preparan los dos antes de tocar ninguno (si uno falla, no se
    ///    modifica ninguno) y se confirman uno tras otro.
    ///  • Cadena de recuperación al cargar: archivo → .bak → respaldos con fecha (del más
    ///    reciente al más antiguo, hasta encontrar uno válido).
    ///  • Los datos cargados se reparan campo a campo (ver <see cref="LayoutValidator"/>).
    ///  • Los formatos de archivo NO cambian respecto a versiones anteriores (matriz JSON de
    ///    fences / de grupos y objeto de ajustes), así que los datos existentes y los
    ///    respaldos antiguos siguen siendo legibles.
    ///  • Ningún fallo se silencia: todo queda en el Logger y los métodos devuelven bool.
    /// </summary>
    public static class StorageService
    {
        /// <summary>Versión del esquema de datos. Súbela al cambiar el formato e implementa la migración.</summary>
        public const int SchemaVersion = 1;

        private const int BackupKeepRecent     = 10;
        private const int BackupKeepDailyDays  = 7;
        private const int MaxCorruptFilesKept  = 3;
        internal static readonly TimeSpan BackupMinInterval = TimeSpan.FromMinutes(10);

        private static readonly object _ioLock = new object();

        private static string _rootFolder = DefaultRootFolder();
        private static string? _migrationCheckedFor;
        private static bool _metaWrittenThisRun;

        // Último contenido escrito con éxito por este proceso: permite NO reescribir el disco
        // cuando nada cambió (autoguardados periódicos, sliders que no cambian el resultado...).
        private static string? _lastLayoutJson;
        private static string? _lastGroupsJson;
        private static string? _lastSettingsJson;

        // ─────────────────────────────────────────────────────────────
        // Paths
        // ─────────────────────────────────────────────────────────────
        private static string DefaultRootFolder() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "KUID");

        /// <summary>Solo para pruebas automatizadas: usa otra carpeta de datos (null = la real).</summary>
        internal static void SetRootFolderForTesting(string? path)
        {
            lock (_ioLock)
            {
                _rootFolder = string.IsNullOrWhiteSpace(path) ? DefaultRootFolder() : path;
                _migrationCheckedFor = null;
                _metaWrittenThisRun = false;
                ForgetWrittenCache();
            }
        }

        private static void ForgetWrittenCache()
        {
            _lastLayoutJson = null;
            _lastGroupsJson = null;
            _lastSettingsJson = null;
        }

        /// <summary>true si el archivo existe y su tamaño coincide con el texto UTF-8 que se iba a escribir.</summary>
        private static bool FileMatchesLength(string path, string text)
        {
            try { return File.Exists(path) && new FileInfo(path).Length == Encoding.UTF8.GetByteCount(text); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static string RootFolder     => _rootFolder;
        public static string LayoutFile     => Path.Combine(_rootFolder, "layout.json");
        public static string SettingsFile   => Path.Combine(_rootFolder, "settings.json");
        public static string BackupFolder   => Path.Combine(_rootFolder, "backups");
        public static string TabGroupsFile  => Path.Combine(_rootFolder, "tabgroups.json");
        public static string MetaFile       => Path.Combine(_rootFolder, "meta.json");

        // ─────────────────────────────────────────────────────────────
        // JSON helpers
        // ─────────────────────────────────────────────────────────────
        private static bool TryParseToken(string? json, out JToken token)
        {
            token = JValue.CreateNull();
            if (string.IsNullOrWhiteSpace(json)) return false;
            try { token = JToken.Parse(json); return true; }
            catch (JsonException) { return false; }
        }

        private static bool IsJsonArray(string? json)
            => TryParseToken(json, out var t) && t.Type == JTokenType.Array;

        private static bool IsJsonObject(string? json)
            => TryParseToken(json, out var t) && t.Type == JTokenType.Object;

        private static string? SafeReadAllText(string path)
        {
            try { return File.ReadAllText(path, Encoding.UTF8); }
            catch (Exception ex)
            {
                Logger.Warn($"No se pudo leer {Path.GetFileName(path)}.", ex);
                return null;
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Logger.Debug("No se pudo borrar " + path, ex); }
        }

        /// <summary>Reintenta brevemente: antivirus e indexadores bloquean archivos por instantes.</summary>
        private static void RetryIO(Action action)
        {
            const int attempts = 3;
            for (int i = 1; ; i++)
            {
                try { action(); return; }
                catch (Exception ex) when (i < attempts && (ex is IOException || ex is UnauthorizedAccessException))
                {
                    Logger.Debug($"E/S bloqueada (intento {i}/{attempts}); reintentando.", ex);
                    Thread.Sleep(60 * i);
                }
            }
        }

        // ─────────────────────────────────────────────────────────────
        // Atomic write (dos fases: Prepare → Commit)
        // ─────────────────────────────────────────────────────────────
        private sealed class PendingWrite
        {
            public string Target = string.Empty;
            public string Temp = string.Empty;
            public Func<string?, bool> Validate = _ => true;
        }

        /// <summary>Escribe el temporal, lo fuerza a disco y comprueba que se relee válido.</summary>
        private static PendingWrite? Prepare(string target, string content, Func<string?, bool> validate)
        {
            string temp = target + ".tmp";
            try
            {
                EnsureRoot();

                using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
                {
                    writer.Write(content);
                    writer.Flush();
                    fs.Flush(true);   // fuerza el volcado real a disco
                }

                if (!validate(File.ReadAllText(temp, Encoding.UTF8)))
                {
                    Logger.Error($"La escritura de {Path.GetFileName(target)} no pasó la verificación; no se aplicó.");
                    TryDelete(temp);
                    return null;
                }

                return new PendingWrite { Target = target, Temp = temp, Validate = validate };
            }
            catch (Exception ex)
            {
                Logger.Error($"No se pudo preparar la escritura de {Path.GetFileName(target)}.", ex);
                TryDelete(temp);
                return null;
            }
        }

        private static bool Commit(PendingWrite p)
        {
            try
            {
                RetryIO(() =>
                {
                    if (!File.Exists(p.Target))
                    {
                        File.Move(p.Temp, p.Target);
                        return;
                    }

                    if (p.Validate(SafeReadAllText(p.Target)))
                    {
                        // El actual es bueno: pasa a ser el nuevo .bak.
                        File.Replace(p.Temp, p.Target, p.Target + ".bak", true);
                    }
                    else
                    {
                        // El actual está dañado: se conserva aparte y NO se toca el .bak bueno.
                        QuarantineCorrupt(p.Target);
                        File.Replace(p.Temp, p.Target, null, true);
                    }
                });
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error($"No se pudo guardar {Path.GetFileName(p.Target)}.", ex);
                TryDelete(p.Temp);
                return false;
            }
        }

        private static bool AtomicWrite(string target, string content, Func<string?, bool> validate)
        {
            var p = Prepare(target, content, validate);
            return p != null && Commit(p);
        }

        private static void QuarantineCorrupt(string target)
        {
            try
            {
                string dest = $"{target}.corrupt-{DateTime.Now:yyyyMMdd_HHmmss}";
                File.Copy(target, dest, true);
                Logger.Warn($"{Path.GetFileName(target)} estaba dañado; se conservó una copia en {Path.GetFileName(dest)}.");

                string dir  = Path.GetDirectoryName(target)!;
                string name = Path.GetFileName(target);
                foreach (var old in Directory.GetFiles(dir, name + ".corrupt-*")
                                             .OrderByDescending(f => f, StringComparer.Ordinal)
                                             .Skip(MaxCorruptFilesKept))
                    TryDelete(old);
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo conservar una copia del archivo dañado.", ex);
            }
        }

        // ─────────────────────────────────────────────────────────────
        // Layout + grupos: guardar
        // ─────────────────────────────────────────────────────────────
        /// <summary>
        /// Guarda layout y (opcionalmente) grupos de pestañas. Devuelve false si algo falló;
        /// en ese caso los archivos anteriores siguen intactos.
        /// </summary>
        public static bool SaveLayout(List<FenceData> fences, List<TabGroupData>? groups = null)
        {
            try
            {
                string layoutJson = JsonConvert.SerializeObject(fences, Formatting.Indented);
                string? groupsJson = groups != null
                    ? JsonConvert.SerializeObject(groups, Formatting.Indented)
                    : null;
                bool hasContent = fences.Count > 0 || (groups != null && groups.Count > 0);

                return SaveLayoutSerialized(layoutJson, groupsJson, hasContent);
            }
            catch (Exception ex)
            {
                Logger.Error("Error inesperado al serializar el layout.", ex);
                return false;
            }
        }

        /// <summary>
        /// Igual que <see cref="SaveLayout"/> pero con el JSON ya generado: permite serializar en el hilo
        /// de interfaz (copia inmutable) y hacer lo lento (disco) en otro hilo. Si el contenido es
        /// idéntico a lo último escrito y el archivo está intacto, no toca el disco.
        /// </summary>
        public static bool SaveLayoutSerialized(string layoutJson, string? groupsJson, bool hasContent)
        {
            lock (_ioLock)
            {
                try
                {
                    if (layoutJson == _lastLayoutJson && groupsJson == _lastGroupsJson
                        && FileMatchesLength(LayoutFile, layoutJson)
                        && (groupsJson == null || FileMatchesLength(TabGroupsFile, groupsJson)))
                        return true;   // nada que escribir

                    // Red de seguridad: si lo que se va a guardar está VACÍO y lo que hay en disco
                    // no lo está, se toma antes un respaldo obligatorio.
                    if (!hasContent && ExistingLayoutHasContent())
                    {
                        Logger.Warn("Se va a guardar un layout vacío sobre uno con contenido; se crea un respaldo previo.");
                        CreateBackup(force: true);
                    }

                    var layoutWrite = Prepare(LayoutFile, layoutJson, IsJsonArray);
                    if (layoutWrite == null) return false;

                    PendingWrite? groupsWrite = null;
                    if (groupsJson != null)
                    {
                        groupsWrite = Prepare(TabGroupsFile, groupsJson, IsJsonArray);
                        if (groupsWrite == null)
                        {
                            TryDelete(layoutWrite.Temp);
                            return false;
                        }
                    }

                    if (!Commit(layoutWrite))
                    {
                        if (groupsWrite != null) TryDelete(groupsWrite.Temp);
                        return false;
                    }

                    if (groupsWrite != null && !Commit(groupsWrite))
                        return false;

                    _lastLayoutJson = layoutJson;
                    _lastGroupsJson = groupsJson;

                    EnsureMeta();
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.Error("Error inesperado al guardar el layout.", ex);
                    return false;
                }
            }
        }

        private static bool ExistingLayoutHasContent()
        {
            if (!File.Exists(LayoutFile)) return false;
            return TryParseToken(SafeReadAllText(LayoutFile), out var t)
                   && t is JArray arr && arr.Count > 0;
        }

        // ─────────────────────────────────────────────────────────────
        // Layout: cargar (con cadena de recuperación)
        // ─────────────────────────────────────────────────────────────
        public static (List<FenceData>? data, string? error) LoadLayout()
        {
            lock (_ioLock)
            {
                MigrateIfNeeded();

                // 1. Archivo principal
                var (data, error) = TryLoadLayout(LayoutFile);
                if (data != null)
                    return (Repaired(data), null);

                // 2. .bak automático
                var (bakData, _) = TryLoadLayout(LayoutFile + ".bak");
                if (bakData != null)
                {
                    Logger.Warn("layout.json dañado o ilegible; restaurado desde layout.json.bak.");
                    return (Repaired(bakData), "El layout principal estaba dañado y se restauró automáticamente.");
                }

                // 3. Respaldos con fecha: del más reciente al más antiguo, hasta uno válido
                foreach (string backup in ListBackups("layout_*.json"))
                {
                    var (backupData, _) = TryLoadLayout(backup);
                    if (backupData != null)
                    {
                        Logger.Warn($"layout.json irrecuperable; restaurado desde {Path.GetFileName(backup)}.");
                        return (Repaired(backupData),
                                $"El layout se restauró desde: {Path.GetFileName(backup)}");
                    }
                }

                if (error != null)
                    Logger.Error("No se pudo cargar el layout ni ninguno de sus respaldos: " + error);

                return (null, error);
            }
        }

        private static List<FenceData> Repaired(List<FenceData> list)
        {
            var notes = new List<string>();
            int repairs = LayoutValidator.SanitizeFences(list, notes);
            if (repairs > 0)
                Logger.Warn($"Layout: {repairs} reparación(es) al cargar. " + string.Join(" | ", notes.Take(10)));
            return list;
        }

        private static (List<FenceData>? data, string? error) TryLoadLayout(string path)
        {
            if (!File.Exists(path)) return (null, null);

            string? json = SafeReadAllText(path);
            if (json == null) return (null, "No se pudo leer el archivo");
            return ParseLayoutText(json);
        }

        private static (List<FenceData>? data, string? error) ParseLayoutText(string json)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(json))
                    return (null, "Archivo vacío");

                if (!TryParseToken(json, out var token))
                    return (null, "JSON inválido");

                if (token.Type != JTokenType.Array)
                    return (null, "Formato inválido");

                var list = token.ToObject<List<FenceData>>();
                return (list ?? new List<FenceData>(), null);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        // ─────────────────────────────────────────────────────────────
        // Grupos de pestañas: cargar
        // ─────────────────────────────────────────────────────────────
        public static (List<TabGroupData>? data, string? error) LoadTabGroups()
        {
            lock (_ioLock)
            {
                string? firstError = null;

                var candidates = new List<string> { TabGroupsFile, TabGroupsFile + ".bak" };
                candidates.AddRange(ListBackups("tabgroups_*.json"));

                for (int i = 0; i < candidates.Count; i++)
                {
                    string path = candidates[i];
                    if (!File.Exists(path)) continue;

                    var (list, error) = TryLoadGroups(path);
                    if (list != null)
                    {
                        if (i > 0)
                        {
                            Logger.Warn($"tabgroups.json dañado o ilegible; restaurado desde {Path.GetFileName(path)}.");
                            firstError ??= "Los grupos de pestañas se restauraron desde un respaldo.";
                        }

                        var notes = new List<string>();
                        int repairs = LayoutValidator.SanitizeGroups(list, notes);
                        if (repairs > 0)
                            Logger.Warn($"Grupos de pestañas: {repairs} reparación(es) al cargar. " + string.Join(" | ", notes.Take(10)));

                        return (list, i > 0 ? firstError : null);
                    }

                    firstError ??= error;
                }

                if (firstError != null)
                    Logger.Error("No se pudieron cargar los grupos de pestañas: " + firstError);

                return (null, firstError);
            }
        }

        private static (List<TabGroupData>? data, string? error) TryLoadGroups(string path)
        {
            try
            {
                string? json = SafeReadAllText(path);
                if (json == null) return (null, "No se pudo leer el archivo");
                if (string.IsNullOrWhiteSpace(json)) return (null, "Archivo vacío");
                if (!TryParseToken(json, out var token)) return (null, "JSON inválido");
                if (token.Type != JTokenType.Array) return (null, "Formato inválido");

                var list = token.ToObject<List<TabGroupData>>();
                return (list ?? new List<TabGroupData>(), null);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        // ─────────────────────────────────────────────────────────────
        // Settings
        // ─────────────────────────────────────────────────────────────
        public static bool SaveSettings(AppSettings settings)
        {
            try
            {
                return SaveSettingsSerialized(JsonConvert.SerializeObject(settings, Formatting.Indented));
            }
            catch (Exception ex)
            {
                Logger.Error("Error inesperado al serializar los ajustes.", ex);
                return false;
            }
        }

        /// <summary>Igual que <see cref="SaveSettings(AppSettings)"/> con el JSON ya generado (ver SaveLayoutSerialized).</summary>
        public static bool SaveSettingsSerialized(string json)
        {
            lock (_ioLock)
            {
                try
                {
                    if (json == _lastSettingsJson && FileMatchesLength(SettingsFile, json))
                        return true;   // nada que escribir

                    if (!AtomicWrite(SettingsFile, json, IsJsonObject)) return false;

                    _lastSettingsJson = json;
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.Error("Error inesperado al guardar los ajustes.", ex);
                    return false;
                }
            }
        }

        public static AppSettings LoadSettings()
        {
            lock (_ioLock)
            {
                MigrateIfNeeded();

                foreach (string path in new[] { SettingsFile, SettingsFile + ".bak" })
                {
                    if (!File.Exists(path)) continue;

                    try
                    {
                        string? json = SafeReadAllText(path);
                        if (!IsJsonObject(json))
                        {
                            Logger.Warn($"{Path.GetFileName(path)} no es un JSON válido; se prueba el siguiente respaldo.");
                            continue;
                        }

                        var jsonSettings = new JsonSerializerSettings
                        {
                            // Sin esto Json.NET AÑADE las reglas guardadas a las reglas por defecto
                            // de la lista inicial y se duplican en cada arranque.
                            ObjectCreationHandling = ObjectCreationHandling.Replace,
                            // Un ajuste con un valor ilegible se ignora (queda el valor por defecto)
                            // en vez de perder TODOS los ajustes.
                            Error = (_, e) =>
                            {
                                Logger.Warn($"Ajuste ignorado ({e.ErrorContext.Path}): {e.ErrorContext.Error.Message}");
                                e.ErrorContext.Handled = true;
                            }
                        };

                        var loaded = JsonConvert.DeserializeObject<AppSettings>(json!, jsonSettings);
                        if (loaded == null) continue;

                        var notes = new List<string>();
                        int repairs = LayoutValidator.SanitizeSettings(loaded, notes);
                        if (repairs > 0)
                            Logger.Warn($"Ajustes: {repairs} reparación(es) al cargar. " + string.Join(" | ", notes.Take(10)));

                        if (path != SettingsFile)
                            Logger.Warn("settings.json dañado; ajustes restaurados desde settings.json.bak.");

                        return loaded;
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"No se pudo interpretar {Path.GetFileName(path)}.", ex);
                    }
                }

                return new AppSettings();
            }
        }

        // ─────────────────────────────────────────────────────────────
        // Backups
        // ─────────────────────────────────────────────────────────────
        /// <summary>
        /// Crea un respaldo con fecha del layout (y de los grupos). Sin <paramref name="force"/>
        /// se limita a uno cada 10 minutos y se omite si el contenido no cambió; así la rotación
        /// conserva historia útil en vez de 10 copias casi idénticas de los últimos minutos.
        /// Nunca respalda un layout.json que no sea válido. Devuelve true si creó un respaldo.
        /// </summary>
        public static bool CreateBackup(bool force = false)
        {
            lock (_ioLock)
            {
                try
                {
                    if (!File.Exists(LayoutFile)) return false;

                    string? layoutText = SafeReadAllText(LayoutFile);
                    if (!IsJsonArray(layoutText))
                    {
                        Logger.Warn("Respaldo omitido: layout.json no es válido.");
                        return false;
                    }

                    Directory.CreateDirectory(BackupFolder);

                    string? latest = ListBackups("layout_*.json").FirstOrDefault();
                    if (latest != null)
                    {
                        if (!force && DateTime.Now - BackupTime(latest) < BackupMinInterval)
                            return false;

                        if (SameBackupContent(layoutText!, latest))
                            return false;
                    }

                    // Nombre único: dos respaldos forzados en el mismo segundo no deben pisarse.
                    string baseStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    string stamp = baseStamp;
                    for (int n = 1; File.Exists(Path.Combine(BackupFolder, $"layout_{stamp}.json")); n++)
                        stamp = $"{baseStamp}_{n}";

                    File.Copy(LayoutFile, Path.Combine(BackupFolder, $"layout_{stamp}.json"), true);

                    if (File.Exists(TabGroupsFile) && IsJsonArray(SafeReadAllText(TabGroupsFile)))
                        File.Copy(TabGroupsFile, Path.Combine(BackupFolder, $"tabgroups_{stamp}.json"), true);

                    PruneBackups("layout");
                    PruneBackups("tabgroups");
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.Warn("No se pudo crear el respaldo.", ex);
                    return false;
                }
            }
        }

        private static bool SameBackupContent(string currentLayoutText, string latestLayoutBackup)
        {
            if (SafeReadAllText(latestLayoutBackup) != currentLayoutText) return false;

            string stamp = Path.GetFileNameWithoutExtension(latestLayoutBackup).Substring("layout_".Length);
            string groupsBackup = Path.Combine(BackupFolder, $"tabgroups_{stamp}.json");

            if (!File.Exists(TabGroupsFile)) return !File.Exists(groupsBackup);
            return File.Exists(groupsBackup)
                   && SafeReadAllText(groupsBackup) == SafeReadAllText(TabGroupsFile);
        }

        /// <summary>Rutas de respaldo que cumplen el patrón, del más reciente al más antiguo (por nombre).</summary>
        private static List<string> ListBackups(string pattern)
        {
            try
            {
                if (!Directory.Exists(BackupFolder)) return new List<string>();
                return Directory.GetFiles(BackupFolder, pattern)
                                .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
                                .ToList();
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo listar la carpeta de respaldos.", ex);
                return new List<string>();
            }
        }

        private static DateTime BackupTime(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            int us = name.IndexOf('_');
            if (us > 0 && name.Length - us - 1 >= 15 &&
                DateTime.TryParseExact(name.Substring(us + 1, 15), "yyyyMMdd_HHmmss",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var t))
                return t;
            return File.GetLastWriteTime(path);
        }

        /// <summary>Conserva los 10 más recientes y, además, el más reciente de cada uno de los últimos 7 días.</summary>
        private static void PruneBackups(string prefix)
        {
            var all  = ListBackups(prefix + "_*.json");
            var keep = new HashSet<string>(all.Take(BackupKeepRecent));
            DateTime today = DateTime.Now.Date;

            foreach (var day in all.Skip(BackupKeepRecent).GroupBy(f => BackupTime(f).Date))
                if ((today - day.Key).TotalDays <= BackupKeepDailyDays)
                    keep.Add(day.First());

            foreach (string file in all.Where(f => !keep.Contains(f)))
                TryDelete(file);
        }

        // ─────────────────────────────────────────────────────────────
        // Import / Export
        // ─────────────────────────────────────────────────────────────
        public static bool ExportLayout(string destinationPath)
        {
            lock (_ioLock)
            {
                try
                {
                    if (!File.Exists(LayoutFile))
                    {
                        Logger.Warn("Exportar: no existe layout.json todavía.");
                        return false;
                    }

                    File.Copy(LayoutFile, destinationPath, true);
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.Error("Error al exportar el layout.", ex);
                    return false;
                }
            }
        }

        public static bool ImportLayout(string sourcePath)
        {
            lock (_ioLock)
            {
                try
                {
                    string json = File.ReadAllText(sourcePath, Encoding.UTF8);

                    // Validar ANTES de tocar nada
                    var (data, error) = ParseLayoutText(json);
                    if (data == null)
                    {
                        Logger.Warn($"Importación rechazada ({Path.GetFileName(sourcePath)}): {error}");
                        return false;
                    }

                    EnsureRoot();
                    CreateBackup(force: true);   // lo actual queda recuperable

                    ForgetWrittenCache();        // el archivo va a cambiar por fuera de SaveLayout
                    return AtomicWrite(LayoutFile, json, IsJsonArray);
                }
                catch (Exception ex)
                {
                    Logger.Error("Error al importar el layout.", ex);
                    return false;
                }
            }
        }

        // ─────────────────────────────────────────────────────────────
        // Esquema / migración
        // ─────────────────────────────────────────────────────────────
        private static int ReadSchemaVersion()
        {
            if (!File.Exists(MetaFile)) return 0;
            if (TryParseToken(SafeReadAllText(MetaFile), out var t) && t is JObject o
                && o["schemaVersion"] != null && o["schemaVersion"]!.Type == JTokenType.Integer)
                return o["schemaVersion"]!.Value<int>();
            return 0;
        }

        private static void WriteMeta()
        {
            var meta = new JObject
            {
                ["schemaVersion"] = SchemaVersion,
                ["savedUtc"]      = DateTime.UtcNow.ToString("o")
            };
            if (AtomicWrite(MetaFile, meta.ToString(Formatting.Indented), IsJsonObject))
                _metaWrittenThisRun = true;
        }

        private static void EnsureMeta()
        {
            if (!_metaWrittenThisRun || !File.Exists(MetaFile))
                WriteMeta();
        }

        /// <summary>
        /// Una sola vez por carpeta de datos y ejecución. Si hay datos de una versión anterior sin
        /// marca de esquema, se copian TAL CUAL a backups\pre-schema1_* antes de que esta versión
        /// los reescriba: si algo sale mal, el usuario puede volver atrás. Después se estampa meta.json.
        /// </summary>
        private static void MigrateIfNeeded()
        {
            if (string.Equals(_migrationCheckedFor, _rootFolder, StringComparison.Ordinal)) return;
            _migrationCheckedFor = _rootFolder;

            try
            {
                int version = ReadSchemaVersion();

                if (version > SchemaVersion)
                {
                    Logger.Warn($"Los datos son del esquema v{version}, más nuevo que esta versión (v{SchemaVersion}). " +
                                "Podrían perderse campos desconocidos al guardar.");
                    return;
                }

                if (version >= SchemaVersion) return;

                bool hasLegacyData = File.Exists(LayoutFile) || File.Exists(TabGroupsFile) || File.Exists(SettingsFile);
                if (!hasLegacyData) return;   // instalación nueva: meta.json se crea en el primer guardado

                string snapshot = Path.Combine(BackupFolder, $"pre-schema{SchemaVersion}_{DateTime.Now:yyyyMMdd_HHmmss}");
                Directory.CreateDirectory(snapshot);
                foreach (string src in new[] { LayoutFile, TabGroupsFile, SettingsFile })
                    if (File.Exists(src))
                        File.Copy(src, Path.Combine(snapshot, Path.GetFileName(src)), true);

                Logger.Info($"Datos de una versión anterior: copia de seguridad previa en {Path.GetFileName(snapshot)}.");
                WriteMeta();
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo completar la comprobación de esquema.", ex);
            }
        }

        // ─────────────────────────────────────────────────────────────
        // Helpers
        // ─────────────────────────────────────────────────────────────
        private static void EnsureRoot()
        {
            Directory.CreateDirectory(_rootFolder);
            Directory.CreateDirectory(BackupFolder);
        }

        public static string StorageInfo =>
            $"Layout: {LayoutFile}\n" +
            $"Settings: {SettingsFile}\n" +
            $"Backups: {BackupFolder}";
    }
}
