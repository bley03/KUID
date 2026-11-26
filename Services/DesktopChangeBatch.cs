using System;
using System.Collections.Generic;
using System.IO;

namespace KUID.Services
{
    /// <summary>Un cambio ya depurado en la carpeta del escritorio.</summary>
    public readonly record struct DesktopChange(string Path, WatcherChangeTypes Type, string? OldPath);

    /// <summary>
    /// Acumula los eventos del FileSystemWatcher durante el debounce y los reduce a los cambios que
    /// realmente importan. Es seguro entre hilos (los eventos llegan desde el pool de hilos).
    ///
    /// Sustituye al antiguo esquema de un único temporizador cuyo closure capturaba los datos del
    /// PRIMER evento: de todo lo que ocurría en el escritorio solo se procesaba el primer archivo.
    ///
    /// Reducciones: Creado+Eliminado = nada (archivo temporal); Creado+Renombrado = Creado con el
    /// nombre final (p. ej. una descarga); Renombrados encadenados = uno solo (o nada si vuelve al
    /// nombre original); Eliminado+Creado = Creado (se sobrescribió); duplicados = uno.
    /// </summary>
    public sealed class DesktopChangeBatch
    {
        private readonly object _gate = new object();
        private readonly List<DesktopChange> _raw = new List<DesktopChange>();

        public int PendingCount { get { lock (_gate) return _raw.Count; } }

        public void Add(string path, WatcherChangeTypes type, string? oldPath = null)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (_gate) _raw.Add(new DesktopChange(path, type, oldPath));
        }

        /// <summary>Devuelve los cambios reducidos, en orden de llegada, y vacía el lote.</summary>
        public IReadOnlyList<DesktopChange> Drain()
        {
            List<DesktopChange> raw;
            lock (_gate)
            {
                raw = new List<DesktopChange>(_raw);
                _raw.Clear();
            }
            return Reduce(raw);
        }

        private static bool Same(string a, string? b)
            => b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static int IndexOf(List<DesktopChange> list, string path, WatcherChangeTypes type)
            => list.FindIndex(c => c.Type == type && Same(c.Path, path));

        private static List<DesktopChange> Reduce(List<DesktopChange> raw)
        {
            var result = new List<DesktopChange>();

            foreach (var c in raw)
            {
                switch (c.Type)
                {
                    case WatcherChangeTypes.Created:
                    {
                        // Eliminado y vuelto a crear con el mismo nombre = se sobrescribió.
                        result.RemoveAll(x => x.Type == WatcherChangeTypes.Deleted && Same(x.Path, c.Path));
                        if (IndexOf(result, c.Path, WatcherChangeTypes.Created) < 0)
                            result.Add(c);
                        break;
                    }

                    case WatcherChangeTypes.Deleted:
                    {
                        int created = IndexOf(result, c.Path, WatcherChangeTypes.Created);
                        if (created >= 0)
                        {
                            // Apareció y desapareció dentro del mismo lote: archivo temporal.
                            result.RemoveAt(created);
                            break;
                        }

                        // Si había sido el destino de un renombrado, lo que desapareció es el original.
                        int renamed = IndexOf(result, c.Path, WatcherChangeTypes.Renamed);
                        if (renamed >= 0)
                        {
                            string original = result[renamed].OldPath ?? c.Path;
                            result.RemoveAt(renamed);
                            if (IndexOf(result, original, WatcherChangeTypes.Deleted) < 0)
                                result.Add(new DesktopChange(original, WatcherChangeTypes.Deleted, null));
                            break;
                        }

                        result.RemoveAll(x => x.Type == WatcherChangeTypes.Changed && Same(x.Path, c.Path));
                        if (IndexOf(result, c.Path, WatcherChangeTypes.Deleted) < 0)
                            result.Add(c);
                        break;
                    }

                    case WatcherChangeTypes.Renamed:
                    {
                        if (c.OldPath == null)
                        {
                            result.Add(c);
                            break;
                        }

                        int created = IndexOf(result, c.OldPath, WatcherChangeTypes.Created);
                        if (created >= 0)
                        {
                            // Se creó con un nombre provisional y se renombró: es nuevo con su nombre final.
                            result[created] = new DesktopChange(c.Path, WatcherChangeTypes.Created, null);
                            break;
                        }

                        int previous = IndexOf(result, c.OldPath, WatcherChangeTypes.Renamed);
                        if (previous >= 0)
                        {
                            string origin = result[previous].OldPath ?? c.OldPath;
                            result.RemoveAt(previous);
                            if (!Same(origin, c.Path))   // si vuelve a su nombre original no queda nada
                                result.Add(new DesktopChange(c.Path, WatcherChangeTypes.Renamed, origin));
                            break;
                        }

                        result.Add(c);
                        break;
                    }

                    default:
                    {
                        bool known = result.Exists(x => Same(x.Path, c.Path) &&
                            (x.Type == WatcherChangeTypes.Created || x.Type == c.Type));
                        if (!known) result.Add(c);
                        break;
                    }
                }
            }

            return result;
        }
    }
}
