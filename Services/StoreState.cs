using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace KUID.Services
{
    /// <summary>
    /// Qué artículos de la tienda tiene instalados el usuario. Se guarda en %AppData%\KUID\store.json y es
    /// independiente de la carpeta Mods: instalar o quitar un efecto no crea ni borra archivos de mods.
    /// LÓGICA PURA (sin WPF): la ruta llega por constructor, así las pruebas no tocan el AppData real.
    /// </summary>
    public sealed class StoreState
    {
        public const string FileName = "store.json";
        private const int FormatVersion = 1;

        private readonly object _gate = new();
        private readonly string _path;
        private readonly HashSet<string> _installed = new(StringComparer.Ordinal);

        public StoreState(string path)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
            Load();
        }

        public static string DefaultPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KUID", FileName);

        private static StoreState? _default;

        /// <summary>Estado real de la aplicación (%AppData%\KUID\store.json).</summary>
        public static StoreState Default => _default ??= new StoreState(DefaultPath);

        /// <summary>Solo para pruebas automatizadas: sustituye el estado real (null = vuelve al real).</summary>
        internal static void SetDefaultForTesting(StoreState? state) => _default = state;

        /// <summary>Se dispara tras instalar o quitar algo (ya guardado en disco).</summary>
        public event Action? Changed;

        public IReadOnlyCollection<string> InstalledIds
        {
            get { lock (_gate) return _installed.OrderBy(i => i, StringComparer.Ordinal).ToArray(); }
        }

        public bool IsInstalled(string? id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (_gate) return _installed.Contains(id);
        }

        /// <summary>Marca el artículo como instalado. Idempotente. Si no se puede guardar, no cambia nada y devuelve false.</summary>
        public bool Install(string? id, out string error) => Mutate(id, add: true, out error);

        /// <summary>Quita el artículo. Idempotente: devuelve true también si no estaba instalado.</summary>
        public bool Uninstall(string? id, out string error) => Mutate(id, add: false, out error);

        public bool Uninstall(string? id) => Uninstall(id, out _);

        private bool Mutate(string? id, bool add, out string error)
        {
            error = string.Empty;
            if (!StoreCatalog.IsValidId(id)) { error = "Identificador de artículo no válido."; return false; }

            bool changed;
            lock (_gate)
            {
                changed = add ? _installed.Add(id!) : _installed.Remove(id!);
                if (changed && !TrySave(out error))
                {
                    // Vuelta atrás: la memoria siempre refleja lo que hay en disco.
                    if (add) _installed.Remove(id!); else _installed.Add(id!);
                    return false;
                }
            }

            if (changed) RaiseChanged();
            return true;
        }

        private void RaiseChanged()
        {
            try { Changed?.Invoke(); }
            catch (Exception ex) { Logger.Warn("Error en un suscriptor del cambio de la tienda.", ex); }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_path)) return;
                JObject doc = JObject.Parse(File.ReadAllText(_path, Encoding.UTF8));
                if (doc["installed"] is not JArray list) return;
                foreach (JToken token in list)
                {
                    if (token.Type != JTokenType.String) continue;
                    string? id = token.Value<string>();
                    if (StoreCatalog.IsValidId(id)) _installed.Add(id!);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo leer el estado de la tienda; se empieza vacío.", ex);
                _installed.Clear();
            }
        }

        /// <summary>Escritura atómica (archivo temporal + reemplazo). Se llama con el cerrojo tomado.</summary>
        private bool TrySave(out string error)
        {
            error = string.Empty;
            string tmp = _path + ".tmp";
            try
            {
                string? dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var doc = new JObject
                {
                    ["version"] = FormatVersion,
                    ["installed"] = new JArray(_installed.OrderBy(i => i, StringComparer.Ordinal))
                };
                File.WriteAllText(tmp, doc.ToString(Formatting.Indented), new UTF8Encoding(false));
                File.Move(tmp, _path, overwrite: true);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* limpieza best-effort */ }
                return false;
            }
        }
    }
}
