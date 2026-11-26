using Microsoft.Win32;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KUID.Views;

namespace KUID.Services
{
    /// <summary>
    /// Fase de diagnóstico: reúne en un único .zip lo necesario para entender un problema en el PC de otra
    /// persona (datos del sistema, ajustes, disposición de paneles y logs) sin pedirle capturas.
    /// Todo es de solo lectura y "best effort": un fallo aquí nunca debe afectar a la aplicación.
    /// La ruta del perfil de usuario (C:\Users\Nombre) se sustituye por %USERPROFILE% en los textos.
    /// </summary>
    public static class DiagnosticsService
    {
        public static string DefaultFileName() => $"KUID-diagnostico-{DateTime.Now:yyyyMMdd-HHmm}.zip";

        /// <summary>Una línea con lo esencial del equipo; se escribe en el log en cada arranque.</summary>
        public static string OneLineSummary()
        {
            try
            {
                var screens = System.Windows.Forms.Screen.AllScreens
                    .Select(s => $"{s.Bounds.Width}x{s.Bounds.Height}{(s.Primary ? "*" : "")}");
                return $"Sistema: {WindowsDescription()} | {RuntimeInformation.FrameworkDescription} | " +
                       $"{(Environment.Is64BitOperatingSystem ? "x64" : "x86")} | pantallas: {string.Join(", ", screens)}";
            }
            catch (Exception ex) { return "Sistema: no disponible (" + ex.GetType().Name + ")"; }
        }

        private static string WindowsDescription()
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (k != null)
                {
                    string name  = k.GetValue("ProductName") as string ?? "Windows";
                    string disp  = (k.GetValue("DisplayVersion") as string) ?? (k.GetValue("ReleaseId") as string) ?? "";
                    string build = k.GetValue("CurrentBuildNumber") as string ?? "";
                    string ubr   = k.GetValue("UBR")?.ToString() ?? "";
                    // ProductName sigue diciendo "Windows 10" en Windows 11: el número de compilación manda.
                    if (int.TryParse(build, out int b) && b >= 22000) name = name.Replace("Windows 10", "Windows 11");
                    return $"{name} {disp} (build {build}.{ubr})".Replace("  ", " ");
                }
            }
            catch { /* best-effort */ }
            return RuntimeInformation.OSDescription;
        }

        public static string BuildSystemInfo()
        {
            var sb = new StringBuilder();
            void Line(string label, Func<string> value)
            {
                try { sb.AppendLine($"{label}: {value()}"); }
                catch (Exception ex) { sb.AppendLine($"{label}: (no disponible: {ex.GetType().Name})"); }
            }

            sb.AppendLine("KUID — informe de diagnóstico");
            Line("Generado", () => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
            Line("Versión de KUID", () => UpdateService.CurrentVersion.ToString());
            Line("Windows", WindowsDescription);
            Line(".NET", () => RuntimeInformation.FrameworkDescription);
            Line("Arquitectura (SO / proceso)", () => $"{(Environment.Is64BitOperatingSystem ? "x64" : "x86")} / {(Environment.Is64BitProcess ? "x64" : "x86")}");
            Line("Idioma de la interfaz", () => System.Globalization.CultureInfo.CurrentUICulture.Name);
            Line("Ejecutado como administrador", () =>
            {
                using var id = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator).ToString();
            });
            Line("Nivel gráfico WPF (0=software, 1, 2=hardware)", () => (RenderCapability.Tier >> 16).ToString());
            Line("Paneles activos", () => FenceManager.Instance.Fences.Count.ToString());
            Line("Carpeta de datos", () => StorageService.RootFolder);

            Line("DPI de la ventana", () =>
            {
                var w = Application.Current?.Windows.OfType<Window>().FirstOrDefault();
                if (w == null) return "(sin ventana)";
                var d = VisualTreeHelper.GetDpi(w);
                return $"{d.PixelsPerInchX:0} ppp (escala {d.DpiScaleX:P0})";
            });

            sb.AppendLine("Pantallas:");
            try
            {
                foreach (var s in System.Windows.Forms.Screen.AllScreens)
                    sb.AppendLine($"  - {s.DeviceName}{(s.Primary ? " (principal)" : "")}: {s.Bounds.Width}x{s.Bounds.Height} en ({s.Bounds.X},{s.Bounds.Y}), " +
                                  $"área útil {s.WorkingArea.Width}x{s.WorkingArea.Height}, {s.BitsPerPixel} bpp");
            }
            catch (Exception ex) { sb.AppendLine("  (no disponible: " + ex.GetType().Name + ")"); }

            return Sanitize(sb.ToString());
        }

        /// <summary>Crea el .zip en <paramref name="zipPath"/> (lo sustituye si existe).</summary>
        public static void ExportReport(string zipPath)
        {
            string tmp = zipPath + ".tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    AddText(zip, "sistema.txt", BuildSystemInfo());
                    AddFile(zip, StorageService.SettingsFile,  "settings.json");
                    AddFile(zip, StorageService.LayoutFile,    "layout.json");
                    AddFile(zip, StorageService.TabGroupsFile, "tabgroups.json");

                    AddIcons(zip);

                    if (Directory.Exists(Logger.LogFolderPath))
                    {
                        foreach (string f in Directory.GetFiles(Logger.LogFolderPath, "kuid_*.log")
                                                      .OrderByDescending(x => x).Take(7))
                            AddFile(zip, f, "logs/" + Path.GetFileName(f));
                    }
                }

                if (File.Exists(zipPath)) File.Delete(zipPath);
                File.Move(tmp, zipPath);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best-effort */ }
                throw;
            }
        }

        /// <summary>
        /// icons/: cada icono tal como lo devuelve Windows (PNG, sin recortar) + icons/info.txt con sus
        /// estadísticas. Permite ver en otro PC exactamente qué bitmap llegó. Solo paneles normales, máx. 80.
        /// </summary>
        private static void AddIcons(ZipArchive zip)
        {
            try
            {
                var info = new StringBuilder();
                int n = 0;
                foreach (var panel in FenceManager.Instance.Fences.ToList())
                {
                    foreach (var sc in panel.Shortcuts.ToList())
                    {
                        if (n >= 80) break;
                        n++;
                        try
                        {
                            var raw = IconLoader.LoadIconRawForDiagnostics(sc.Path);
                            string file = $"icons/{n:00}-{SafeName(sc.Name)}.png";
                            info.AppendLine($"{n:00} {sc.Name}");
                            info.AppendLine($"   ruta: {sc.Path}");
                            info.AppendLine($"   {IconLoader.DescribeIcon(raw)}");
                            if (raw is BitmapSource bmp)
                            {
                                var enc = new PngBitmapEncoder();
                                enc.Frames.Add(BitmapFrame.Create(bmp));
                                using var ms = new MemoryStream();
                                enc.Save(ms);
                                var entry = zip.CreateEntry(file, CompressionLevel.Optimal);
                                using var es = entry.Open();
                                es.Write(ms.GetBuffer(), 0, (int)ms.Length);
                            }
                        }
                        catch (Exception ex) { info.AppendLine($"   error: {ex.GetType().Name}: {ex.Message}"); }
                    }
                }
                AddText(zip, "icons/info.txt", Sanitize(info.ToString()));
            }
            catch (Exception ex) { AddText(zip, "icons/error.txt", ex.GetType().Name + ": " + ex.Message); }
        }

        private static string SafeName(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            var clean = new string((name ?? "icono").Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
            if (clean.Length == 0) clean = "icono";
            return clean.Length > 40 ? clean.Substring(0, 40) : clean;
        }

        private static void AddText(ZipArchive zip, string entryName, string text)
        {
            var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            w.Write(text);
        }

        private static void AddFile(ZipArchive zip, string path, string entryName)
        {
            try
            {
                if (!File.Exists(path)) return;
                string text;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs, Encoding.UTF8))
                    text = r.ReadToEnd();
                AddText(zip, entryName, Sanitize(text));
            }
            catch (Exception ex)
            {
                // Un archivo ilegible no debe impedir el resto del informe: se deja constancia dentro del zip.
                AddText(zip, entryName + ".error.txt", $"No se pudo leer {Path.GetFileName(path)}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        /// <summary>Quita el nombre de usuario de Windows de las rutas (también en su forma escapada de JSON).</summary>
        private static string Sanitize(string text)
        {
            try
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (string.IsNullOrEmpty(profile)) return text;
                text = Regex.Replace(text, Regex.Escape(profile), "%USERPROFILE%", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, Regex.Escape(profile.Replace("\\", "\\\\")), "%USERPROFILE%", RegexOptions.IgnoreCase);
            }
            catch { /* best-effort */ }
            return text;
        }
    }
}
