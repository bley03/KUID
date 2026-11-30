using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace KUID.Services
{
    /// <summary>
    /// Identidad estable de un archivo o carpeta en NTFS/ReFS. Windows asigna a cada elemento un ID interno que NO cambia
    /// al moverlo o renombrarlo dentro del mismo volumen. KUID lo guarda junto a la ruta y, cuando la ruta deja de existir,
    /// le pregunta a Windows dónde está ahora ese ID: así el panel sigue al elemento aunque el usuario lo mueva.
    /// Límite: mover entre discos distintos equivale a copiar+borrar y el ID se pierde.
    /// </summary>
    internal static class FileIdentity
    {
        private const uint FILE_SHARE_ALL = 0x7;                   // READ | WRITE | DELETE
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000; // necesario para abrir carpetas
        private const int  FileIdInfoClass = 18;
        private const int  ExtendedFileIdType = 2;
        private static readonly IntPtr InvalidHandle = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct FILE_ID_INFO { public ulong VolumeSerialNumber; public ulong Id0; public ulong Id1; }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILE_ID_DESCRIPTOR { public uint dwSize; public int Type; public ulong Id0; public ulong Id1; }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security,
                                                 uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandleEx(IntPtr h, int infoClass, out FILE_ID_INFO info, uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenFileById(IntPtr volumeHint, ref FILE_ID_DESCRIPTOR id, uint access,
                                                  uint share, IntPtr security, uint flags);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint GetFinalPathNameByHandleW(IntPtr h, StringBuilder path, uint len, uint flags);

        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

        /// <summary>ID del elemento ("volumen:id") o "" si no se puede leer (red, FAT, sin permisos…).</summary>
        public static string TryGetId(string path)
        {
            IntPtr h = InvalidHandle;
            try
            {
                if (string.IsNullOrWhiteSpace(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return "";
                h = CreateFileW(path, 0, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                if (h == InvalidHandle) return "";
                if (!GetFileInformationByHandleEx(h, FileIdInfoClass, out var info, (uint)Marshal.SizeOf<FILE_ID_INFO>())) return "";
                return $"{info.VolumeSerialNumber:X16}:{info.Id0:X16}{info.Id1:X16}";
            }
            catch (Exception err) { Logger.Debug("No se pudo leer el ID del archivo", err); return ""; }
            finally { if (h != InvalidHandle && h != IntPtr.Zero) CloseHandle(h); }
        }

        /// <summary>Dónde está ahora el elemento con ese ID (null si no se encuentra o está en la Papelera).</summary>
        public static string? TryFindPath(string fileId)
        {
            try
            {
                if (!TryParse(fileId, out ulong vol, out ulong id0, out ulong id1)) return null;

                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (!drive.IsReady || drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) continue;

                    IntPtr hint = CreateFileW(drive.RootDirectory.FullName, 0, FILE_SHARE_ALL, IntPtr.Zero,
                                              OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                    if (hint == InvalidHandle) continue;
                    try
                    {
                        if (!GetFileInformationByHandleEx(hint, FileIdInfoClass, out var rootInfo, (uint)Marshal.SizeOf<FILE_ID_INFO>())) continue;
                        if (rootInfo.VolumeSerialNumber != vol) continue;   // otro volumen

                        var desc = new FILE_ID_DESCRIPTOR { Type = ExtendedFileIdType, Id0 = id0, Id1 = id1 };
                        desc.dwSize = (uint)Marshal.SizeOf<FILE_ID_DESCRIPTOR>();

                        IntPtr h = OpenFileById(hint, ref desc, 0, FILE_SHARE_ALL, IntPtr.Zero, FILE_FLAG_BACKUP_SEMANTICS);
                        if (h == InvalidHandle) return null;   // ese ID ya no existe en este volumen
                        try
                        {
                            var sb = new StringBuilder(1024);
                            uint n = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0);
                            if (n == 0 || n >= sb.Capacity) return null;

                            string p = sb.ToString();
                            if (p.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) p = @"\\" + p.Substring(8);
                            else if (p.StartsWith(@"\\?\", StringComparison.Ordinal)) p = p.Substring(4);

                            // Borrar manda el elemento a la Papelera: sigue existiendo con el mismo ID, pero no cuenta como «encontrado».
                            if (p.IndexOf(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase) >= 0) return null;
                            return p;
                        }
                        finally { CloseHandle(h); }
                    }
                    finally { CloseHandle(hint); }
                }
            }
            catch (Exception err) { Logger.Debug("No se pudo localizar el archivo por su ID", err); }
            return null;
        }

        private static bool TryParse(string s, out ulong vol, out ulong id0, out ulong id1)
        {
            vol = id0 = id1 = 0;
            if (string.IsNullOrEmpty(s)) return false;
            string[] parts = s.Split(':');
            if (parts.Length != 2 || parts[1].Length != 32) return false;
            return ulong.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber, null, out vol) &&
                   ulong.TryParse(parts[1].AsSpan(0, 16), System.Globalization.NumberStyles.HexNumber, null, out id0) &&
                   ulong.TryParse(parts[1].AsSpan(16, 16), System.Globalization.NumberStyles.HexNumber, null, out id1);
        }
    }
}
