using System;
using System.Collections.Generic;

namespace KUID.Services
{
    /// <summary>Lo que se sabe de la ventana en primer plano. Sin dependencias de Win32 (para poder probarla).</summary>
    /// <param name="ProcessName">Nombre del proceso, normalizado (minúsculas, sin «.exe»); vacío si no se pudo leer.</param>
    /// <param name="CoversMonitor">La ventana cubre el monitor ENTERO (incluida la barra de tareas).</param>
    /// <param name="HasCaption">La ventana tiene barra de título (las ventanas normales y maximizadas la tienen).</param>
    /// <param name="IsOwnProcess">La ventana es de KUID.</param>
    public readonly record struct ForegroundSnapshot(
        string ProcessName, bool CoversMonitor, bool HasCaption, bool IsOwnProcess);

    public static class ProcessNames
    {
        /// <summary>«Game.EXE » → «game». Nulo o vacío → cadena vacía.</summary>
        public static string Normalize(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            string s = name.Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            return s.Trim().ToLowerInvariant();
        }

        /// <summary>Conjunto normalizado; tolera lista nula y entradas vacías o repetidas.</summary>
        public static HashSet<string> NormalizeAll(IEnumerable<string?>? names)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (names == null) return set;
            foreach (var n in names)
            {
                string s = Normalize(n);
                if (s.Length > 0) set.Add(s);
            }
            return set;
        }
    }

    /// <summary>Detección de «hay un juego / app a pantalla completa delante». LÓGICA PURA.</summary>
    public static class GameDetection
    {
        /// <summary>Procesos del propio Windows que cubren la pantalla sin ser un juego (escritorio, inicio, bloqueo…).</summary>
        private static readonly HashSet<string> ShellProcesses = new(StringComparer.Ordinal)
        {
            "explorer", "searchhost", "searchapp", "startmenuexperiencehost",
            "shellexperiencehost", "lockapp", "textinputhost"
        };

        /// <summary>
        /// Orden de decisión (el primero que aplica gana):
        ///  1. Sin datos, KUID o el shell de Windows → no es juego.
        ///  2. En la lista de ignorados → no es juego (p. ej. un reproductor de vídeo).
        ///  3. En la lista de juegos del usuario → es juego (aunque esté en ventana).
        ///  4. Pantalla completa sin barra de título (borderless / exclusivo) → es juego, si la detección está activa.
        /// Una ventana maximizada normal NO cuenta: tiene barra de título y no tapa la barra de tareas.
        /// </summary>
        public static bool IsGameCandidate(
            ForegroundSnapshot? snapshot,
            ISet<string> gameProcesses,
            ISet<string> ignoredProcesses,
            bool detectFullscreen)
        {
            if (snapshot is not { } s) return false;
            if (s.IsOwnProcess) return false;

            // Se normaliza aquí también: el contrato de las listas es «nombres normalizados», y así un
            // sensor que entregue «Game.EXE» no rompe la coincidencia.
            string name = ProcessNames.Normalize(s.ProcessName);
            if (ShellProcesses.Contains(name)) return false;
            if (name.Length > 0 && ignoredProcesses.Contains(name)) return false;
            if (name.Length > 0 && gameProcesses.Contains(name)) return true;
            return detectFullscreen && s.CoversMonitor && !s.HasCaption;
        }

        /// <summary>¿La ventana cubre todo el rectángulo del monitor (con una pequeña tolerancia en píxeles)?</summary>
        public static bool CoversMonitor(
            int winLeft, int winTop, int winRight, int winBottom,
            int monLeft, int monTop, int monRight, int monBottom,
            int tolerance = 2)
        {
            if (monRight <= monLeft || monBottom <= monTop) return false;   // monitor inválido
            return winLeft   <= monLeft   + tolerance
                && winTop    <= monTop    + tolerance
                && winRight  >= monRight  - tolerance
                && winBottom >= monBottom - tolerance;
        }
    }

    /// <summary>
    /// Histéresis: para entrar en modo juego hacen falta N muestras seguidas a favor y para salir M en contra.
    /// Así un Alt+Tab rápido, un diálogo del juego o un parpadeo de ventana no activan/desactivan el modo.
    /// </summary>
    public sealed class GameStateTracker
    {
        private readonly int _enterAfter;
        private readonly int _exitAfter;
        private int _streak;

        public bool Active { get; private set; }

        public GameStateTracker(int enterAfter = 2, int exitAfter = 3)
        {
            _enterAfter = Math.Max(1, enterAfter);
            _exitAfter  = Math.Max(1, exitAfter);
        }

        /// <summary>Registra una muestra y devuelve el estado resultante.</summary>
        public bool Update(bool candidate)
        {
            if (candidate == Active)
            {
                _streak = 0;
                return Active;
            }

            _streak++;
            if (_streak >= (Active ? _exitAfter : _enterAfter))
            {
                Active = !Active;
                _streak = 0;
            }
            return Active;
        }

        public void Reset()
        {
            Active = false;
            _streak = 0;
        }
    }
}
