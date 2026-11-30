using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace KUID.Services
{
    /// <summary>
    /// Tipos de letra que el usuario puede elegir para los títulos de los paneles y los nombres de los iconos.
    /// Solo se usan fuentes que ya trae Windows u Office (no se instala nada): lo que no esté en el equipo se oculta.
    /// </summary>
    internal static class FontChoices
    {
        /// <summary>Selección curada, agrupada por estilo. Cada una se muestra en su propio tipo de letra.</summary>
        public static readonly (string Group, string[] Fonts)[] Featured =
        {
            ("Limpias y modernas", new[] { "Segoe UI", "Segoe UI Variable Display", "Bahnschrift", "Calibri", "Candara", "Corbel", "Trebuchet MS", "Verdana", "Tahoma", "Century Gothic", "Franklin Gothic Medium", "Gill Sans MT" }),
            ("Gamer y tecnológicas", new[] { "Bahnschrift Condensed", "Consolas", "Cascadia Code", "Cascadia Mono", "Lucida Console", "Courier New", "Impact", "OCR A Extended", "Agency FB", "Bauhaus 93", "Eras Bold ITC" }),
            ("Elegantes (serif)", new[] { "Georgia", "Cambria", "Constantia", "Palatino Linotype", "Book Antiqua", "Sylfaen", "Rockwell", "Baskerville Old Face" }),
            ("Manuscritas y creativas", new[] { "Segoe Print", "Segoe Script", "Ink Free", "Gabriola", "Comic Sans MS", "Lucida Handwriting", "Mistral", "Brush Script MT", "Papyrus", "Chiller" })
        };

        private static List<string>? _installed;

        /// <summary>Nombres de todas las familias instaladas, ordenados (se calcula una vez).</summary>
        public static IReadOnlyList<string> Installed()
        {
            if (_installed != null) return _installed;
            try
            {
                _installed = Fonts.SystemFontFamilies
                    .Select(f => f.Source)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
            catch (Exception err)
            {
                Logger.Warn("No se pudo leer la lista de fuentes instaladas", err);
                _installed = new List<string>();
            }
            return _installed;
        }

        public static bool IsInstalled(string name)
            => Installed().Contains(name, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// FontFamily a usar: vacío = la fuente original de ese elemento (<paramref name="defaultStack"/>).
        /// Si la elegida no existe en el equipo, WPF cae a «Segoe UI» sin romper nada.
        /// </summary>
        public static FontFamily Resolve(string? name, string defaultStack)
        {
            string n = FenceLook.NormFont(name);
            return n.Length == 0 ? new FontFamily(defaultStack) : new FontFamily(n + ", Segoe UI");
        }
    }
}
