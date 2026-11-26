using System;
using System.Collections.Generic;

namespace KUID.Services
{
    /// <summary>
    /// Atajo de teclado de Peek (mostrar los paneles sobre cualquier ventana). Lógica pura, sin WPF.
    /// Se guarda como texto canónico («Ctrl+Alt+Space») y admite al menos un modificador (Ctrl, Alt, Shift o Win)
    /// más UNA tecla: Espacio, letra, número, F1–F12 o acento grave.
    /// </summary>
    public readonly record struct PeekHotkey(bool Ctrl, bool Alt, bool Shift, bool Win, string Key)
    {
        /// <summary>Atajo por defecto. Win+Espacio es el cambio de idioma de Windows y chocaba con él.</summary>
        public static PeekHotkey Default => new(true, true, false, false, "Space");

        private static readonly Dictionary<string, int> KeyCodes = BuildKeyCodes();   // token canónico → código virtual
        private static readonly Dictionary<string, string> Canonical = BuildCanonical(); // token en minúsculas → canónico

        private static Dictionary<string, int> BuildKeyCodes()
        {
            var map = new Dictionary<string, int>(StringComparer.Ordinal) { ["Space"] = 0x20, ["Backtick"] = 0xC0 };
            for (char c = 'A'; c <= 'Z'; c++) map[c.ToString()] = c;          // VK_A…VK_Z = código ASCII
            for (char c = '0'; c <= '9'; c++) map[c.ToString()] = c;          // VK_0…VK_9 = código ASCII
            for (int i = 1; i <= 12; i++) map["F" + i] = 0x70 + (i - 1);      // VK_F1…VK_F12
            return map;
        }

        private static Dictionary<string, string> BuildCanonical()
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var token in KeyCodes.Keys) map[token.ToLowerInvariant()] = token;
            map["espacio"] = "Space";
            map["grave"]   = "Backtick";
            map["`"]       = "Backtick";
            return map;
        }

        /// <summary>Código de tecla virtual de Windows de la tecla principal (0 si no es válida).</summary>
        public int VirtualKey => Key != null && KeyCodes.TryGetValue(Key, out int vk) ? vk : 0;

        public bool HasModifier => Ctrl || Alt || Shift || Win;

        public bool IsValid => HasModifier && VirtualKey != 0;

        /// <summary>¿Los modificadores pulsados son EXACTAMENTE los del atajo? (Ctrl+Alt+Shift+Espacio no dispara Ctrl+Alt+Espacio.)</summary>
        public bool ModifiersMatch(bool ctrl, bool alt, bool shift, bool win) =>
            ctrl == Ctrl && alt == Alt && shift == Shift && win == Win;

        /// <summary>Texto canónico que se guarda en los ajustes: «Ctrl+Alt+Space».</summary>
        public string Format()
        {
            var parts = new List<string>(5);
            if (Ctrl)  parts.Add("Ctrl");
            if (Alt)   parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Win)   parts.Add("Win");
            parts.Add(Key ?? "");
            return string.Join("+", parts);
        }

        /// <summary>Texto para mostrar al usuario: «Ctrl + Alt + Espacio».</summary>
        public string Display()
        {
            var parts = new List<string>(5);
            if (Ctrl)  parts.Add("Ctrl");
            if (Alt)   parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Win)   parts.Add("Win");
            parts.Add(Key switch { "Space" => "Espacio", "Backtick" => "`", _ => Key ?? "" });
            return string.Join(" + ", parts);
        }

        /// <summary>Piezas para dibujar las teclas una a una: ["Ctrl", "Alt", "Espacio"].</summary>
        public IReadOnlyList<string> DisplayParts() =>
            Display().Split(new[] { " + " }, StringSplitOptions.RemoveEmptyEntries);

        public static bool TryParse(string? text, out PeekHotkey hotkey)
        {
            hotkey = default;
            if (string.IsNullOrWhiteSpace(text)) return false;

            bool ctrl = false, alt = false, shift = false, win = false;
            string? key = null;

            foreach (string raw in text.Split('+'))
            {
                string token = raw.Trim().ToLowerInvariant();
                if (token.Length == 0) return false;

                switch (token)
                {
                    case "ctrl":
                    case "control": if (ctrl)  return false; ctrl  = true; continue;
                    case "alt":     if (alt)   return false; alt   = true; continue;
                    case "shift":   if (shift) return false; shift = true; continue;
                    case "win":
                    case "windows": if (win)   return false; win   = true; continue;
                }

                if (key != null) return false;                       // dos teclas principales
                if (!Canonical.TryGetValue(token, out key)) return false;
            }

            var candidate = new PeekHotkey(ctrl, alt, shift, win, key ?? "");
            if (!candidate.IsValid) return false;
            hotkey = candidate;
            return true;
        }

        /// <summary>El atajo guardado, o el de por defecto si el texto no es válido.</summary>
        public static PeekHotkey ResolveOrDefault(string? text) =>
            TryParse(text, out var hotkey) ? hotkey : Default;

        /// <summary>Token canónico para una letra, número, F1–F12, Espacio o acento grave; null si la tecla no se admite.</summary>
        public static string? TokenForKey(string? name) =>
            name != null && Canonical.TryGetValue(name.Trim().ToLowerInvariant(), out var token) ? token : null;
    }
}
