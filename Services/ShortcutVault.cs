using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using KUID.Models;

namespace KUID.Services
{
    /// <summary>
    /// Mantiene vivos los accesos de los paneles aunque el usuario toque el escritorio de Windows.
    ///
    /// Problema: un panel solo guardaba la ruta del acceso (p. ej. C:\Users\X\Desktop\Chrome.lnk). Si el usuario
    /// borraba ese .lnk del escritorio, o movía la carpeta Escritorio a otro disco, la ruta dejaba de existir
    /// y el icono dejaba de funcionar.
    ///
    /// Solución en tres capas:
    ///  1) Copia privada: al añadir un .lnk/.url se copia a %AppData%\KUID\Shortcuts (pesa unos bytes). El acceso
    ///     sigue abriendo la aplicación aunque el original desaparezca del escritorio.
    ///  2) Reubicación: si la ruta original no existe, se busca el mismo nombre en el escritorio actual
    ///     (escritorio movido a otra carpeta, OneDrive, etc.) y se actualiza la ruta.
    ///  3) Aviso: si no hay nada que abrir, el acceso se marca como IsMissing (⚠) y el usuario puede reubicarlo.
    /// </summary>
    internal static class ShortcutVault
    {
        public static string VaultDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KUID", "Shortcuts");

        private static bool IsBackupable(string path)
        {
            string ext = Path.GetExtension(path);
            return ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".url", StringComparison.OrdinalIgnoreCase);
        }

        private static bool Exists(string? p)
            => !string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p));

        /// <summary>Copia el .lnk/.url a la carpeta privada. Devuelve la ruta de la copia, o "" si no aplica.</summary>
        public static string TryBackup(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || ShellVirtualItems.IsVirtual(path)) return "";
                if (!File.Exists(path) || !IsBackupable(path)) return "";
                if (path.StartsWith(VaultDir, StringComparison.OrdinalIgnoreCase)) return path;

                Directory.CreateDirectory(VaultDir);
                string key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..10];
                string dest = Path.Combine(VaultDir, key + "_" + Path.GetFileName(path));
                File.Copy(path, dest, true);
                return dest;
            }
            catch (Exception err)
            {
                Logger.Debug("No se pudo guardar la copia privada del acceso", err);
                return "";
            }
        }

        /// <summary>Ruta que realmente hay que abrir / de la que hay que sacar el icono.</summary>
        public static string EffectivePath(FenceShortcut sc)
        {
            if (ShellVirtualItems.IsVirtual(sc.Path) || Exists(sc.Path)) return sc.Path;
            if (!string.IsNullOrEmpty(sc.BackupPath) && File.Exists(sc.BackupPath)) return sc.BackupPath;
            return sc.Path;
        }

        /// <summary>
        /// Revalida un acceso: reubica si el escritorio cambió, crea la copia privada si falta y marca IsMissing.
        /// Devuelve true si algo cambió (ruta, copia o estado), para que quien llama guarde el layout.
        /// </summary>
        public static bool Resolve(FenceShortcut sc)
        {
            bool changed = false;

            if (ShellVirtualItems.IsVirtual(sc.Path))
            {
                if (sc.IsMissing) { sc.IsMissing = false; changed = true; }
                return changed;
            }

            if (!Exists(sc.Path))
            {
                // 1) Seguir al elemento por su ID de Windows (lo movieron a otra carpeta del mismo disco).
                string? moved = !string.IsNullOrEmpty(sc.FileId) ? FileIdentity.TryFindPath(sc.FileId) : null;
                // 2) Si no, buscar el mismo nombre en el escritorio actual (escritorio movido).
                if (moved == null || !Exists(moved)) moved = FindOnCurrentDesktop(sc.Path);
                if (moved != null)
                {
                    sc.Path = moved;
                    sc.BackupPath = TryBackup(moved);
                    changed = true;
                }
            }

            string effective;
            if (Exists(sc.Path))
            {
                // Se anota el ID la primera vez (o en accesos antiguos) para poder seguirlo si lo mueven.
                if (string.IsNullOrEmpty(sc.FileId))
                {
                    string id = FileIdentity.TryGetId(sc.Path);
                    if (id.Length > 0) { sc.FileId = id; changed = true; }
                }

                // Original presente: asegura (o renueva) la copia privada.
                if (string.IsNullOrEmpty(sc.BackupPath) || !File.Exists(sc.BackupPath))
                {
                    string b = TryBackup(sc.Path);
                    if (!string.Equals(b, sc.BackupPath, StringComparison.Ordinal)) { sc.BackupPath = b; changed = true; }
                }
                effective = sc.Path;
            }
            else
            {
                effective = !string.IsNullOrEmpty(sc.BackupPath) && File.Exists(sc.BackupPath) ? sc.BackupPath : "";
            }

            bool missing = effective.Length == 0 || IsLnkTargetGone(effective);
            if (sc.IsMissing != missing) { sc.IsMissing = missing; changed = true; }
            return changed;
        }

        /// <summary>Busca el mismo nombre de archivo en las carpetas de escritorio actuales (por si se movió el Escritorio).</summary>
        private static string? FindOnCurrentDesktop(string oldPath)
        {
            string name = Path.GetFileName(oldPath);
            if (string.IsNullOrEmpty(name)) return null;

            foreach (string dir in DesktopDirectories())
            {
                string candidate = Path.Combine(dir, name);
                if (!string.Equals(candidate, oldPath, StringComparison.OrdinalIgnoreCase) && Exists(candidate))
                    return candidate;
            }
            return null;
        }

        public static IEnumerable<string> DesktopDirectories()
        {
            var list = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };

            foreach (string envName in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            {
                string? root = Environment.GetEnvironmentVariable(envName);
                if (string.IsNullOrWhiteSpace(root)) continue;
                list.Add(Path.Combine(root, "Desktop"));
                list.Add(Path.Combine(root, "Escritorio"));
            }

            return list.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d))
                       .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>true si el .lnk apunta a un archivo/carpeta de disco que ya no existe (app desinstalada).</summary>
        private static bool IsLnkTargetGone(string path)
        {
            try
            {
                if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return false;

                Type? t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return false;
                object? shell = Activator.CreateInstance(t);
                if (shell == null) return false;

                dynamic link = ((dynamic)shell).CreateShortcut(path);
                string target = Environment.ExpandEnvironmentVariables((string)(link.TargetPath ?? ""));

                // Sin destino (apps de la Tienda, ms-settings:, shell:…): no se puede comprobar → se da por válido.
                if (string.IsNullOrWhiteSpace(target)) return false;
                if (!Path.IsPathRooted(target)) return false;

                return !Exists(target);
            }
            catch (Exception err)
            {
                Logger.Debug("No se pudo leer el destino del acceso", err);
                return false;
            }
        }
    }
}
