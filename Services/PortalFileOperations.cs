using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace KUID.Services
{
    public enum CopyOutcome { Copied, SkippedSamePlace, SkippedMissing, SkippedIntoItself, Failed }

    public sealed record CopyItemResult(string Source, string? Destination, CopyOutcome Outcome, string? Error = null)
    {
        /// <summary>true si se copió con otro nombre porque ya existía uno igual en el destino.</summary>
        public bool WasRenamed =>
            Outcome == CopyOutcome.Copied && Destination != null &&
            !string.Equals(Path.GetFileName(Destination.TrimEnd('\\', '/')),
                           Path.GetFileName(Source.TrimEnd('\\', '/')),
                           StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Copia de archivos y carpetas hacia la carpeta de un Portal. Diseñada para no perder datos:
    ///  • NUNCA sobrescribe: si el nombre ya existe se copia como «nombre (2).ext».
    ///  • Una carpeta nunca se copia dentro de sí misma ni de una de sus subcarpetas (copia recursiva sin fin).
    ///  • No sigue enlaces/uniones de directorio al copiar el contenido de una carpeta.
    ///  • Un fallo en un elemento no detiene a los demás; una copia de carpeta a medias se deshace.
    ///  • Soporta cancelación y NO toca la interfaz: se puede ejecutar en un hilo secundario.
    /// </summary>
    public static class PortalFileOperations
    {
        private static readonly char[] Separators = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };

        public static string NormalizeFull(string path) => Path.GetFullPath(path).TrimEnd(Separators);

        /// <summary>true si <paramref name="candidate"/> es <paramref name="container"/> o está dentro de ella (Windows: sin distinguir mayúsculas).</summary>
        public static bool IsInside(string candidate, string container)
        {
            string c = NormalizeFull(candidate);
            string p = NormalizeFull(container);

            return string.Equals(c, p, StringComparison.OrdinalIgnoreCase)
                || c.StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>El primer nombre libre: «a.txt», «a (2).txt», «a (3).txt»…</summary>
        public static string UniqueDestination(string desiredPath, Func<string, bool> exists, bool isDirectory = false)
        {
            if (!exists(desiredPath)) return desiredPath;

            string dir  = Path.GetDirectoryName(desiredPath) ?? string.Empty;
            string name = isDirectory ? Path.GetFileName(desiredPath) : Path.GetFileNameWithoutExtension(desiredPath);
            string ext  = isDirectory ? string.Empty : Path.GetExtension(desiredPath);

            for (int n = 2; n < 10_000; n++)
            {
                string candidate = Path.Combine(dir, $"{name} ({n}){ext}");
                if (!exists(candidate)) return candidate;
            }

            throw new IOException("No se encontró un nombre libre para " + desiredPath);
        }

        public static IReadOnlyList<CopyItemResult> CopyInto(
            IEnumerable<string> sources, string destinationFolder, CancellationToken cancellationToken = default)
        {
            var results = new List<CopyItemResult>();
            Func<string, bool> exists = p => File.Exists(p) || Directory.Exists(p);

            foreach (string source in sources)
            {
                if (cancellationToken.IsCancellationRequested) break;

                try
                {
                    results.Add(CopyOne(source, destinationFolder, exists, cancellationToken));
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    results.Add(new CopyItemResult(source, null, CopyOutcome.Failed, ex.Message));
                }
            }

            return results;
        }

        private static CopyItemResult CopyOne(string source, string destinationFolder,
                                              Func<string, bool> exists, CancellationToken ct)
        {
            bool isFile = File.Exists(source);
            bool isDir  = !isFile && Directory.Exists(source);
            if (!isFile && !isDir)
                return new CopyItemResult(source, null, CopyOutcome.SkippedMissing);

            string sourceFull = NormalizeFull(source);
            string destFolderFull = NormalizeFull(destinationFolder);
            string parent = Path.GetDirectoryName(sourceFull) ?? string.Empty;

            // Ya está en esa carpeta: no hay nada que copiar.
            if (string.Equals(parent, destFolderFull, StringComparison.OrdinalIgnoreCase))
                return new CopyItemResult(source, null, CopyOutcome.SkippedSamePlace);

            // Una carpeta no puede copiarse dentro de sí misma (ni de una subcarpeta suya).
            if (isDir && IsInside(destFolderFull, sourceFull))
                return new CopyItemResult(source, null, CopyOutcome.SkippedIntoItself);

            Directory.CreateDirectory(destFolderFull);

            string desired = Path.Combine(destFolderFull, Path.GetFileName(sourceFull));
            string dest = UniqueDestination(desired, exists, isDir);

            try
            {
                if (isFile) File.Copy(sourceFull, dest, overwrite: false);
                else CopyDirectory(sourceFull, dest, ct);
            }
            catch
            {
                // El destino era un nombre libre que acabamos de reservar: si queda una carpeta a
                // medias (error o cancelación) se deshace; jamás se toca nada que ya existiera.
                if (isDir) TryDeleteDirectory(dest);
                throw;
            }

            return new CopyItemResult(source, dest, CopyOutcome.Copied);
        }

        private static void CopyDirectory(string sourceDir, string targetDir, CancellationToken ct)
        {
            Directory.CreateDirectory(targetDir);

            foreach (string file in Directory.GetFiles(sourceDir))
            {
                ct.ThrowIfCancellationRequested();
                File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), overwrite: false);
            }

            foreach (string dir in Directory.GetDirectories(sourceDir))
            {
                ct.ThrowIfCancellationRequested();

                // Enlaces simbólicos y uniones pueden apuntar a un ancestro: se omiten.
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                {
                    Logger.Debug("Enlace de directorio omitido al copiar: " + dir);
                    continue;
                }

                CopyDirectory(dir, Path.Combine(targetDir, Path.GetFileName(dir)), ct);
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
            catch (Exception ex) { Logger.Warn("No se pudo deshacer una copia incompleta: " + path, ex); }
        }
    }
}
