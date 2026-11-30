using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace KUID.Services
{
    /// <summary>
    /// Elementos «virtuales» del shell de Windows (Papelera, Este equipo, Panel de control, Red…).
    /// No tienen ruta en disco: Windows los arrastra con el formato «Shell IDList Array» y no con FileDrop.
    /// Se guardan en el layout como su nombre de análisis, p. ej. <c>::{645FF040-5081-101B-9F08-00AA002F954E}</c>,
    /// y se abren con <c>explorer.exe shell:::{GUID}</c>.
    /// </summary>
    public static class ShellVirtualItems
    {
        private const string ShellIdListFormat = "Shell IDList Array";
        private const int SIGDN_NORMALDISPLAY = 0;
        private const int SIGDN_DESKTOPABSOLUTEPARSING = unchecked((int)0x80028000);

        public static bool IsVirtual([NotNullWhen(true)] string? path)
            => !string.IsNullOrEmpty(path) && path.StartsWith("::{", StringComparison.Ordinal);

        /// <summary>true si el arrastre trae algo que podemos añadir (archivos reales o elementos del shell).</summary>
        public static bool HasDroppable(System.Windows.IDataObject data)
            => data.GetDataPresent(System.Windows.DataFormats.FileDrop) || data.GetDataPresent(ShellIdListFormat);

        /// <summary>
        /// Rutas soltadas: primero las de FileDrop (mismo orden de siempre, el reordenado depende de ello)
        /// y después lo que solo venga en «Shell IDList Array» (elementos virtuales o selecciones mixtas).
        /// </summary>
        public static string[] GetDroppedPaths(System.Windows.IDataObject data)
        {
            var result = new List<string>();
            try
            {
                if (data.GetDataPresent(System.Windows.DataFormats.FileDrop) &&
                    data.GetData(System.Windows.DataFormats.FileDrop) is string[] files)
                    result.AddRange(files);
            }
            catch (Exception err) { Logger.Debug("No se pudo leer FileDrop", err); }

            foreach (var v in GetVirtualPaths(data))
                if (!result.Contains(v, StringComparer.OrdinalIgnoreCase)) result.Add(v);

            return result.ToArray();
        }

        private static List<string> GetVirtualPaths(System.Windows.IDataObject data)
        {
            var list = new List<string>();
            IntPtr block = IntPtr.Zero;
            try
            {
                if (!data.GetDataPresent(ShellIdListFormat)) return list;
                if (data.GetData(ShellIdListFormat) is not MemoryStream ms) return list;

                byte[] b = ms.ToArray();
                if (b.Length < 8) return list;

                // CIDA: UINT cidl; UINT aoffset[cidl + 1]  (aoffset[0] = carpeta padre, el resto = hijos)
                uint cidl = BitConverter.ToUInt32(b, 0);
                if (cidl == 0 || cidl > 512 || b.Length < 4 + 4 * (cidl + 1)) return list;

                block = Marshal.AllocHGlobal(b.Length);
                Marshal.Copy(b, 0, block, b.Length);
                IntPtr parent = block + (int)BitConverter.ToUInt32(b, 4);

                for (int i = 0; i < cidl; i++)
                {
                    IntPtr child = block + (int)BitConverter.ToUInt32(b, 8 + 4 * i);
                    IntPtr abs = ILCombine(parent, child);
                    if (abs == IntPtr.Zero) continue;
                    try
                    {
                        string? name = NameOf(abs, SIGDN_DESKTOPABSOLUTEPARSING);
                        // Elementos virtuales (Papelera…) Y archivos/carpetas reales: con una selección mixta
                        // Windows puede no mandar FileDrop, y entonces solo esta lista trae todo.
                        if (!string.IsNullOrEmpty(name) &&
                            (IsVirtual(name) || File.Exists(name) || Directory.Exists(name)))
                            list.Add(name!);
                    }
                    finally { ILFree(abs); }
                }
            }
            catch (Exception err) { Logger.Debug("No se pudo leer Shell IDList Array", err); }
            finally { if (block != IntPtr.Zero) Marshal.FreeHGlobal(block); }
            return list;
        }

        /// <summary>Nombre visible y localizado («Papelera de reciclaje»).</summary>
        public static string GetDisplayName(string path)
        {
            IntPtr pidl = IntPtr.Zero;
            try
            {
                if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out _) == 0 && pidl != IntPtr.Zero)
                {
                    string? n = NameOf(pidl, SIGDN_NORMALDISPLAY);
                    if (!string.IsNullOrWhiteSpace(n)) return n!.Trim();
                }
            }
            catch (Exception err) { Logger.Debug("No se pudo obtener el nombre del elemento del shell", err); }
            finally { if (pidl != IntPtr.Zero) ILFree(pidl); }
            return "Elemento del sistema";
        }

        /// <summary>Vacía la Papelera de reciclaje de todas las unidades (el usuario ya confirmó). Devuelve true si quedó vacía.</summary>
        public static bool EmptyRecycleBin()
        {
            try
            {
                const uint SHERB_NOCONFIRMATION = 0x1;
                int hr = SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION);
                // 0 = correcto · 0x8000FFFF = ya estaba vacía (Windows lo devuelve como error aunque no lo es)
                if (hr == 0 || hr == unchecked((int)0x8000FFFF)) return true;
                Logger.Warn($"SHEmptyRecycleBin devolvió 0x{hr:X8}");
                return false;
            }
            catch (Exception err) { Logger.Warn("No se pudo vaciar la Papelera", err); return false; }
        }

        public static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:" + path) { UseShellExecute = true }); }
            catch (Exception err) { Logger.Warn("No se pudo abrir el elemento del sistema", err); }
        }

        private static string? NameOf(IntPtr pidl, int sigdn)
        {
            if (SHGetNameFromIDList(pidl, sigdn, out IntPtr p) != 0 || p == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(p); }
            finally { Marshal.FreeCoTaskMem(p); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);
        [DllImport("shell32.dll")] private static extern IntPtr ILCombine(IntPtr pidl1, IntPtr pidl2);
        [DllImport("shell32.dll")] private static extern void ILFree(IntPtr pidl);
        [DllImport("shell32.dll")] private static extern int SHGetNameFromIDList(IntPtr pidl, int sigdn, out IntPtr ppszName);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHParseDisplayName(string name, IntPtr bindingContext, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
    }
}
