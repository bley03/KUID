using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace KUID.Services
{
    /// <summary>Descripción de una versión publicada, obtenida del manifiesto remoto.</summary>
    public class UpdateManifest
    {
        public string Version { get; set; } = "0.0.0";
        public string Notes { get; set; } = string.Empty;
        public string DownloadUrl { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;
        public bool Mandatory { get; set; } = false;
    }

    /// <summary>
    /// Comprueba si existe una versión más nueva de KUID, la descarga y lanza
    /// el instalador — para que el usuario nunca tenga que ir a la web a buscar
    /// la última versión manualmente.
    ///
    /// CONFIGURACIÓN REQUERIDA ANTES DE PUBLICAR: cambia <see cref="ManifestUrl"/>
    /// por la URL real donde publiques tu manifiesto (un simple archivo JSON
    /// alojado junto al instalador, en tu propio servidor o como asset de un
    /// GitHub Release). Formato esperado:
    /// <code>
    /// {
    ///   "version": "1.1.0",
    ///   "notes": "Notas de la versión...",
    ///   "downloadUrl": "https://.../KUID_Setup_1.1.0.exe",
    ///   "sha256": "opcional, para verificar integridad",
    ///   "mandatory": false
    /// }
    /// </code>
    /// Ningún método de esta clase lanza excepciones hacia el llamador salvo
    /// <see cref="DownloadAsync"/>, que las envuelve para que la UI muestre un
    /// mensaje claro en vez de un crash.
    /// </summary>
    public static class UpdateService
    {
        // PENDIENTE: poner aquí la URL real del manifiesto (update.json) antes de publicar. Ejemplo con GitHub Releases:
        //   https://github.com/USUARIO/REPOSITORIO/releases/latest/download/update.json
        // Mientras contenga "USUARIO", la comprobación se omite sin tocar la red.
        // OJO: esta URL queda dentro de cada versión publicada; cámbiala lo menos posible.
        public const string ManifestUrl = "https://github.com/bley03/KUID/releases/latest/download/update.json";

        private static bool IsConfigured => !ManifestUrl.Contains("USUARIO", StringComparison.OrdinalIgnoreCase);

        /// <summary>Solo https (o http a localhost, para probar): evita que alguien en la red cambie el instalador.</summary>
        internal static bool IsSafeUrl(string? url) =>
            Uri.TryCreate(url, UriKind.Absolute, out Uri? u) &&
            (u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback));

        private static bool IsValidSha256(string? s) =>
            !string.IsNullOrWhiteSpace(s) && s.Replace("-", "").Length == 64 &&
            s.Replace("-", "").All(Uri.IsHexDigit);

        private static readonly HttpClient _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        public static Version CurrentVersion =>
            Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);

        /// <summary>Consulta el manifiesto remoto. Devuelve null si no hay novedades o si falla la red (nunca lanza).</summary>
        public static async Task<UpdateManifest?> CheckAsync()
        {
            try
            {
                if (!IsConfigured)
                {
                    Logger.Info("Actualizaciones: ManifestUrl sin configurar; se omite la comprobación.");
                    return null;
                }

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                string json = await _http.GetStringAsync(ManifestUrl, cts.Token).ConfigureAwait(false);

                UpdateManifest? manifest = JsonConvert.DeserializeObject<UpdateManifest>(json);
                if (manifest == null || string.IsNullOrWhiteSpace(manifest.DownloadUrl))
                    return null;

                // Sin https o sin un SHA-256 válido no se ofrece la actualización: el instalador se ejecuta en el equipo del usuario.
                if (!IsSafeUrl(manifest.DownloadUrl) || !IsValidSha256(manifest.Sha256))
                {
                    Logger.Info("Actualizaciones: el manifiesto no es seguro (falta https o SHA-256 válido); se ignora.");
                    return null;
                }

                if (!Version.TryParse(manifest.Version, out Version? remoteVersion) || remoteVersion == null)
                    return null;

                return remoteVersion > CurrentVersion ? manifest : null;
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo comprobar actualizaciones.", ex);
                return null;
            }
        }

        /// <summary>Descarga el instalador a una carpeta temporal y verifica su checksum si el manifiesto lo incluye.</summary>
        public static async Task<string> DownloadAsync(UpdateManifest manifest, IProgress<double>? progress, CancellationToken ct)
        {
            if (!IsSafeUrl(manifest.DownloadUrl) || !IsValidSha256(manifest.Sha256))
                throw new InvalidOperationException("La actualización no cumple los requisitos de seguridad (https y SHA-256).");

            string tempDir = Path.Combine(Path.GetTempPath(), "KUID_Update");
            Directory.CreateDirectory(tempDir);

            string fileName = "KUID_Setup.exe";
            try
            {
                string candidate = Path.GetFileName(new Uri(manifest.DownloadUrl).LocalPath);
                if (!string.IsNullOrWhiteSpace(candidate)) fileName = candidate;
            }
            catch (System.Exception err) { Logger.Debug("URL de descarga no estándar; se usa el nombre por defecto", err); }

            string destination = Path.Combine(tempDir, fileName);

            using HttpResponseMessage response = await _http
                .GetAsync(manifest.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength;
            long readBytes = 0;

            using (Stream httpStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            using (var fileStream = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await httpStream.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                    readBytes += read;

                    if (totalBytes.HasValue && totalBytes.Value > 0)
                        progress?.Report((double)readBytes / totalBytes.Value * 100.0);
                }
            }

            if (!VerifyChecksum(destination, manifest.Sha256))
            {
                try { File.Delete(destination); } catch (System.Exception err) { Logger.Debug("No se pudo borrar la descarga incompleta", err); }
                throw new InvalidOperationException("La verificación del archivo descargado falló (el SHA-256 no coincide).");
            }

            return destination;
        }

        private static bool VerifyChecksum(string filePath, string expectedSha256)
        {
            try
            {
                using SHA256 sha = SHA256.Create();
                using FileStream stream = File.OpenRead(filePath);
                byte[] hash = sha.ComputeHash(stream);
                string computed = BitConverter.ToString(hash).Replace("-", "");
                return string.Equals(computed, expectedSha256.Replace("-", ""), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                Logger.Error("Error verificando el checksum de la actualización.", ex);
                return false;
            }
        }

        /// <summary>Lanza el instalador descargado en modo silencioso y cierra la instancia actual.</summary>
        public static void LaunchInstallerAndExit(string installerPath)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = installerPath,
                    UseShellExecute = true,
                    Arguments = installerPath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)
                        ? string.Empty
                        : "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS"
                };
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Logger.Error("No se pudo iniciar el instalador de la actualización.", ex);
                System.Windows.MessageBox.Show(
                    "No se pudo iniciar el instalador automáticamente.\n\nPuedes ejecutarlo manualmente desde:\n" + installerPath,
                    "KUID — Actualización",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }

            System.Windows.Application.Current?.Shutdown();
        }
    }
}
