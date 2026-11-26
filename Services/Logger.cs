using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace KUID.Services
{
    /// <summary>
    /// Registro de diagnóstico en archivo, de solo-escritura y "best effort":
    /// un fallo al registrar NUNCA debe interrumpir la aplicación.
    ///
    /// Se guarda en %AppData%\KUID\logs\kuid_yyyyMMdd.log y se conservan
    /// automáticamente los últimos 14 días (ver <see cref="CleanupOldLogs"/>).
    /// Esto permite diagnosticar errores reportados por usuarios sin pedirles
    /// capturas de pantalla, y es la base para soporte técnico a futuro.
    /// </summary>
    public static class Logger
    {
        private static readonly object _lock = new object();

        private static string LogFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "KUID", "logs");

        private static string CurrentLogFile =>
            Path.Combine(LogFolder, $"kuid_{DateTime.Now:yyyyMMdd}.log");

        public static string LogFolderPath => LogFolder;

        /// <summary>Solo para pruebas automatizadas: redirige los logs a otra carpeta.</summary>
        internal static void SetFolderForTesting(string folder) => LogFolder = folder;

        public static void Info(string message) => Write("INFO ", message, null);

        /// <summary>
        /// Para fallos ESPERABLES con valor de respaldo (p. ej. un icono que no carga, un color mal
        /// escrito). Solo escribe en compilaciones Debug para no llenar el log en producción; los
        /// argumentos ni siquiera se evalúan en Release.
        /// </summary>
        [System.Diagnostics.Conditional("DEBUG")]
        public static void Debug(string message, Exception? ex = null) => Write("DEBUG", message, ex);

        public static void Warn(string message, Exception? ex = null) => Write("WARN ", message, ex);

        // ── Diagnóstico de campo ────────────────────────────────────────────
        // A diferencia de Debug, SÍ escribe en Release: durante las pruebas en otros PC es lo que permite ver
        // qué devolvió Windows en la máquina del usuario. Se apaga con DiagnosticsEnabled = false.
        public static bool DiagnosticsEnabled { get; set; } = true;
        private static readonly HashSet<string> _diagSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void Diag(string message)
        {
            if (DiagnosticsEnabled) Write("DIAG ", message, null);
        }

        /// <summary>Como <see cref="Diag"/>, pero una sola vez por clave y sesión (evita repetir una línea por recarga de icono).</summary>
        public static void DiagOnce(string key, string message)
        {
            if (!DiagnosticsEnabled) return;
            lock (_lock)
            {
                if (_diagSeen.Count > 5000) return;      // tope: nunca crece sin límite
                if (!_diagSeen.Add(key)) return;
            }
            Write("DIAG ", message, null);
        }

        public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

        private static void Write(string level, string message, Exception? ex)
        {
            try
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(LogFolder);

                    var sb = new StringBuilder();
                    sb.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append("] ");
                    sb.Append(level).Append(' ').Append(message);

                    if (ex != null)
                    {
                        sb.Append(" :: ").Append(ex.GetType().Name).Append(": ").Append(ex.Message);
                        sb.Append(Environment.NewLine).Append(ex.StackTrace);
                    }

                    File.AppendAllText(CurrentLogFile, sb.ToString() + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
                // El logging es un extra: si falla, no debe tumbar la app.
            }
        }

        /// <summary>Elimina archivos de log con más de <paramref name="daysToKeep"/> días. Llamar una vez al iniciar.</summary>
        public static void CleanupOldLogs(int daysToKeep = 14)
        {
            try
            {
                if (!Directory.Exists(LogFolder))
                    return;

                DateTime cutoff = DateTime.Now.AddDays(-daysToKeep);

                foreach (string file in Directory.GetFiles(LogFolder, "kuid_*.log"))
                {
                    try
                    {
                        if (File.GetLastWriteTime(file) < cutoff)
                            File.Delete(file);
                    }
                    catch
                    {
                        // best-effort
                    }
                }
            }
            catch
            {
                // best-effort
            }
        }
    }
}
