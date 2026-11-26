using KUID.Models;
using KUID.Services;
using FontAwesome.Sharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace KUID.Services
{
    /// <summary>
    /// Carga de iconos de archivos, carpetas y elementos del shell (cadena de respaldos: icono del .lnk, miniatura
    /// del shell, lista de imágenes del sistema, ExtractIconEx…). Antes vivía dentro de FencePanel; ahora lo comparten
    /// los paneles, los grupos de pestañas, la configuración global y el diagnóstico.
    /// </summary>
    internal static class IconLoader
    {
        // ── Icon loading ───────────────────────────────────────────────────────
        // Estático: lo reutilizan también los grupos de pestañas (antes sus iconos salían en blanco).
        internal static ImageSource LoadIcon(string path)
        {
            var raw = LoadIconRaw(path);
            try
            {
                var fitted = FitIconToContent(raw);
                if (raw is BitmapSource rb)
                    Logger.DiagOnce("icon:" + path,
                        $"Icono: {path} → {rb.PixelWidth}x{rb.PixelHeight} {rb.Format}" +
                        (ReferenceEquals(fitted, raw) ? "" : " [recortado y reescalado]"));
                return fitted;
            }
            catch (System.Exception err) { Logger.Debug("Falló el ajuste del icono al contenido", err); return raw; }
        }

        /// <summary>
        /// Windows a veces devuelve un lienzo de 256 px con el icono REAL pequeño (16/32/48 px) centrado y
        /// transparente alrededor (iconos sin frame grande, distinto según versión de Windows, DPI y
        /// miniaturas). Si el contenido visible ocupa poco del lienzo, se recorta a su caja y se reescala
        /// para que llene la celda como el resto.
        /// </summary>
        private static ImageSource FitIconToContent(ImageSource src)
        {
            if (src is not BitmapSource bmp) return src;

            BitmapSource b = bmp;
            if (b.Format != PixelFormats.Bgra32 && b.Format != PixelFormats.Pbgra32)
                b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);

            int w = b.PixelWidth, h = b.PixelHeight;
            if (w < 16 || h < 16) return src;

            int stride = w * 4;
            byte[] px = new byte[stride * h];
            b.CopyPixels(px, stride, 0);

            // En lienzos grandes se ignora una franja del borde: Windows a veces dibuja un marco fino alrededor del
            // icono pequeño (caso real: instaladores con icono de 32 px). Ese marco abarcaba todo el lienzo y
            // hacía creer que el icono lo llenaba. Un icono que de verdad llega al borde sigue contando como
            // "lleno" porque su contenido interior ocupa casi todo.
            int edge = w >= 128 && h >= 128 ? Math.Max(4, Math.Min(w, h) / 32) : 0;

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = edge; y < h - edge; y++)
            {
                int row = y * stride;
                for (int x = edge; x < w - edge; x++)
                {
                    if (px[row + x * 4 + 3] <= 24) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxX < 0) return src;                       // todo transparente: no tocar

            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            double fill = Math.Max(cw / (double)w, ch / (double)h);
            if (fill >= 0.72) return src;                   // ya llena bien la celda

            const int target = 256;
            const double content = 232;                     // margen de ~12 px
            double scale = content / Math.Max(cw, ch);
            double dw = cw * scale, dh = ch * scale;

            var crop = new CroppedBitmap(b, new Int32Rect(minX, minY, cw, ch));
            crop.Freeze();

            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen())
                dc.DrawImage(crop, new Rect((target - dw) / 2, (target - dh) / 2, dw, dh));
            var rtb = new RenderTargetBitmap(target, target, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        /// <summary>Solo diagnóstico: el icono tal cual lo devuelve la cadena de carga, sin recortar.</summary>
        internal static ImageSource LoadIconRawForDiagnostics(string path) => LoadIconRaw(path);

        /// <summary>Solo diagnóstico: resumen en texto de un icono (tamaño, caja visible, opacidad, esquinas).</summary>
        internal static string DescribeIcon(ImageSource? src)
        {
            try
            {
                if (src is not BitmapSource bmp) return "no es un bitmap";
                BitmapSource b = bmp;
                if (b.Format != PixelFormats.Bgra32 && b.Format != PixelFormats.Pbgra32)
                    b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                int w = b.PixelWidth, h = b.PixelHeight, stride = w * 4;
                byte[] px = new byte[stride * h];
                b.CopyPixels(px, stride, 0);

                int minX = w, minY = h, maxX = -1, maxY = -1, opaque = 0, visible = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        byte a = px[y * stride + x * 4 + 3];
                        if (a > 240) opaque++;
                        if (a <= 16) continue;
                        visible++;
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }

                string Corner(int x, int y)
                {
                    int i = y * stride + x * 4;
                    return $"#{px[i + 3]:X2}{px[i + 2]:X2}{px[i + 1]:X2}{px[i]:X2}";
                }
                string box = maxX < 0 ? "vacío" : $"caja visible {maxX - minX + 1}x{maxY - minY + 1} en ({minX},{minY})";
                double total = (double)w * h;
                return $"{w}x{h} {bmp.Format}; {box}; opacos {opaque / total:P0}; visibles {visible / total:P0}; " +
                       $"esquinas ARGB sup-izq {Corner(0, 0)} sup-der {Corner(w - 1, 0)} inf-izq {Corner(0, h - 1)} inf-der {Corner(w - 1, h - 1)} centro {Corner(w / 2, h / 2)}";
            }
            catch (System.Exception err) { return "error al analizar: " + err.GetType().Name; }
        }

        private static ImageSource LoadIconRaw(string path)
        {
            try
            {
                // Elementos virtuales del shell (Papelera, Este equipo…): el propio shell da su icono (vacía/llena).
                if (ShellVirtualItems.IsVirtual(path))
                {
                    var vi = LoadIconViaShellItemFactory(path, 256);
                    return IsUsableIcon(vi, 16) ? vi! : FallbackIcon();
                }

                // Carpetas: un único icono de carpeta (sistema → vectorial). No pasan por la cadena de miniaturas.
                if (Directory.Exists(path)) return GetFolderIcon();

                bool isLnk = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);

                // ── .lnk-first path ────────────────────────────────────────────
                // Steam shortcuts store the real icon in IconLocation (a .ico file).
                // We MUST try this BEFORE IShellItemImageFactory because the Shell
                // sometimes returns a generic/blank bitmap for steam:// shortcuts
                // that passes IsUsableIcon but is not the actual game icon.
                if (isLnk)
                {
                    // ① IconLocation inside the .lnk (Steam stores game .ico here)
                    var sIco = LoadIconFromLnkIconLocation(path);
                    if (IsUsableIcon(sIco, 32)) return sIco!;

                    // ② Resolve the .lnk target exe and try the full chain on it
                    string? target = ResolveLnkTarget(path);
                    if (target != null && Directory.Exists(target)) return GetFolderIcon();
                    if (target != null && File.Exists(target))
                    {
                        var t1 = LoadIconViaShellItemFactory(target, 256);
                        if (IsUsableIcon(t1, 48)) return t1!;

                        var t2 = LoadViaExtractIconEx(target, 0, jumbo: true);
                        if (IsUsableIcon(t2, 64)) return t2!;

                        var t3 = LoadSiblingIco(target);
                        if (IsUsableIcon(t3, 16)) return t3!;

                        var t4 = LoadViaExtractIconEx(target, 0, jumbo: false);
                        if (IsUsableIcon(t4, 16)) return ScaleUpIcon(t4!, 256)!;
                    }

                    // ③ Shell thumbnail on the .lnk itself (last resort for .lnk)
                    var sShell1 = LoadIconViaShellItemFactory(path, 256);
                    if (IsUsableIcon(sShell1, 48)) return sShell1!;

                    var sShell2 = LoadIconViaShellItemFactory(path, 128);
                    if (IsUsableIcon(sShell2, 48)) return sShell2!;

                    var sJumbo = LoadViaExtractIconEx(path, 0, jumbo: true);
                    if (IsUsableIcon(sJumbo, 64)) return sJumbo!;

                    var sFi = LoadViaSHGetFileInfo(path);
                    if (IsUsableIcon(sFi, 16)) return ScaleUpIcon(sFi!, 256)!;

                    return FallbackIcon();
                }

                // ── Normal (non-.lnk) path ─────────────────────────────────────
                // ① Shell thumbnail — best for .exe and most regular files
                var s1 = LoadIconViaShellItemFactory(path, 256);
                if (IsUsableIcon(s1, 48)) return s1!;

                var s2 = LoadIconViaShellItemFactory(path, 128);
                if (IsUsableIcon(s2, 48)) return s2!;

                // ② SHIL_JUMBO system image list (256px)
                var s3 = LoadViaExtractIconEx(path, 0, jumbo: true);
                if (IsUsableIcon(s3, 64)) return s3!;

                // ③ ExtractIconEx large, scaled up
                var s4 = LoadViaExtractIconEx(path, 0, jumbo: false);
                if (IsUsableIcon(s4, 16)) return ScaleUpIcon(s4!, 256)!;

                // ④ SHGetFileInfo fallback
                var s5 = LoadViaSHGetFileInfo(path);
                if (IsUsableIcon(s5, 16)) return ScaleUpIcon(s5!, 256)!;

                // ⑤ Sibling .ico
                var s6 = LoadSiblingIco(path);
                if (IsUsableIcon(s6, 16)) return s6!;
            }
            catch (System.Exception err) { Logger.Debug("Falló la cadena de carga de icono", err); }

            return FallbackIcon();
        }

        /// <summary>
        /// Reads the IconLocation field stored inside a .lnk file via IShellLink.
        /// Steam shortcuts store their icon as a .ico file path — e.g.
        /// C:\Program Files (x86)\Steam\steam\games\XXXXXXXX.ico
        /// </summary>
        /// <summary>
        /// Reads the IconLocation field from inside a .lnk file via IShellLink.
        /// Steam shortcuts point to a .ico file — e.g.
        /// C:\Program Files (x86)\Steam\steam\games\XXXXXXXX.ico
        /// </summary>
        private static ImageSource? LoadIconFromLnkIconLocation(string lnkPath)
        {
            try
            {
                var shellLink = (IShellLink)new ShellLink();
                var persist   = (IPersistFile)shellLink;
                persist.Load(lnkPath, 0 /* STGM_READ */);

                // 1024-char buffer — some Steam/Epic paths exceed 260 chars
                var iconPathBuf = new System.Text.StringBuilder(1024);
                shellLink.GetIconLocation(iconPathBuf, 1024, out int iconIndex);
                string iconLocation = iconPathBuf.ToString().Trim();

                if (string.IsNullOrWhiteSpace(iconLocation)) return null;

                // Expand environment variables like %SystemRoot%, %ProgramFiles%
                iconLocation = Environment.ExpandEnvironmentVariables(iconLocation);

                if (!File.Exists(iconLocation)) return null;

                // If it's a .ico file, load it directly into a MemoryStream
                // so BitmapImage.EndInit() does not race against a closed FileStream.
                if (iconLocation.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    byte[] icoBytes = File.ReadAllBytes(iconLocation);
                    using var ms = new System.IO.MemoryStream(icoBytes);
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.StreamSource    = ms;
                    img.CacheOption     = BitmapCacheOption.OnLoad; // reads into memory before ms disposes
                    img.DecodePixelWidth = 128;
                    img.EndInit();
                    img.Freeze();
                    return img;
                }

                // Otherwise extract icon at the given index from the exe/dll
                IntPtr[] hLarge = new IntPtr[1];
                int extracted = ExtractIconEx(iconLocation, iconIndex, hLarge, null, 1);
                if (extracted > 0 && hLarge[0] != IntPtr.Zero)
                {
                    var bmp = Imaging.CreateBitmapSourceFromHIcon(
                        hLarge[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    DestroyIcon(hLarge[0]);
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch (System.Exception err) { Logger.Debug("Falló el icono desde HICON", err); }
            return null;
        }

        /// <summary>Resolves a .lnk target path via IShellLink.</summary>
        private static string? ResolveLnkTarget(string lnkPath)
        {
            try
            {
                var shellLink = (IShellLink)new ShellLink();
                var persist   = (IPersistFile)shellLink;
                persist.Load(lnkPath, 0);

                var targetBuf = new System.Text.StringBuilder(260);
                shellLink.GetPath(targetBuf, 260, IntPtr.Zero, 0);
                string target = targetBuf.ToString();
                return string.IsNullOrWhiteSpace(target) ? null : target;
            }
            catch (System.Exception err) { Logger.Debug("Falló la resolución del destino del .lnk", err); return null; }
        }

        // ── Icono de carpeta (único y compartido) ──────────────────────────────
        private static ImageSource? _folderIcon;
        private static readonly object _folderIconLock = new();

        /// <summary>Icono genérico de carpeta: el del sistema (jumbo) y, si falla, uno dibujado. Se calcula una vez.</summary>
        internal static ImageSource GetFolderIcon()
        {
            lock (_folderIconLock)
            {
                if (_folderIcon != null) return _folderIcon;
                ImageSource? icon = null;
                try { icon = LoadSystemFolderIcon(); }
                catch (System.Exception err) { Logger.Debug("Falló el icono de carpeta del sistema", err); }
                _folderIcon = icon ?? DrawFolderIcon();
                return _folderIcon;
            }
        }

        /// <summary>Pide al shell el icono de "una carpeta cualquiera" (USEFILEATTRIBUTES: no toca el disco).</summary>
        private static ImageSource? LoadSystemFolderIcon()
        {
            SHFILEINFO fi = new();
            IntPtr r = SHGetFileInfo("folder", FILE_ATTRIBUTE_DIRECTORY, out fi,
                (uint)Marshal.SizeOf<SHFILEINFO>(),
                SHGFI_SYSICONINDEX | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES);
            if (r == IntPtr.Zero) return null;

            // ① 256 px (SHIL_JUMBO)
            int hr = SHGetImageList(SHIL_JUMBO, ref IID_IImageList, out IImageList? imgList);
            if (hr == 0 && imgList != null)
            {
                int hr2 = imgList.GetIcon(fi.iIcon, ILD_TRANSPARENT, out IntPtr hIcon);
                if (hr2 == 0 && hIcon != IntPtr.Zero)
                {
                    var bmp = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    DestroyIcon(hIcon);
                    bmp.Freeze();
                    if (IsUsableIcon(bmp, 48)) return bmp;
                }
            }

            // ② 32 px escalado
            SHFILEINFO fi2 = new();
            IntPtr r2 = SHGetFileInfo("folder", FILE_ATTRIBUTE_DIRECTORY, out fi2,
                (uint)Marshal.SizeOf<SHFILEINFO>(),
                SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES);
            if (r2 != IntPtr.Zero && fi2.hIcon != IntPtr.Zero)
            {
                var small = Imaging.CreateBitmapSourceFromHIcon(fi2.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                DestroyIcon(fi2.hIcon);
                small.Freeze();
                if (IsUsableIcon(small, 16)) return ScaleUpIcon(small, 256);
            }
            return null;
        }

        /// <summary>Carpeta vectorial (sin dependencias): último recurso si el shell no devuelve nada.</summary>
        private static ImageSource DrawFolderIcon()
        {
            var back = new LinearGradientBrush(Color.FromRgb(0xE6, 0xA9, 0x1F), Color.FromRgb(0xC9, 0x8A, 0x0B), 90);
            var front = new LinearGradientBrush(Color.FromRgb(0xFF, 0xD5, 0x5E), Color.FromRgb(0xF2, 0xB1, 0x25), 90);
            back.Freeze(); front.Freeze();

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                // pestaña + fondo
                dc.DrawGeometry(back, null, Geometry.Parse("M 24,56 Q 24,44 36,44 L 96,44 L 112,62 L 220,62 Q 232,62 232,74 L 232,200 Q 232,212 220,212 L 36,212 Q 24,212 24,200 Z"));
                // frente
                dc.DrawGeometry(front, null, Geometry.Parse("M 16,92 Q 16,80 28,80 L 228,80 Q 240,80 240,92 L 240,206 Q 240,218 228,218 L 28,218 Q 16,218 16,206 Z"));
            }
            var bmp = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        /// <summary>
        /// true si src no es nulo, es lo bastante grande y no es un bitmap vacío/liso.
        /// Antes solo se muestreaba la columna 0 (4 píxeles): los iconos con margen transparente a la
        /// izquierda — como las carpetas — se descartaban como "vacíos". Ahora se muestrea una rejilla completa.
        /// </summary>
        private static bool IsUsableIcon(ImageSource? src, int minPx)
        {
            if (src == null) return false;
            if (src is not BitmapSource bmp) return true;
            if (bmp.PixelWidth < minPx || bmp.PixelHeight < minPx) return false;

            try
            {
                BitmapSource b = bmp;
                if (b.Format != PixelFormats.Bgra32 && b.Format != PixelFormats.Pbgra32)
                    b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);

                int w = b.PixelWidth, h = b.PixelHeight;
                int stride = w * 4;
                byte[] px = new byte[stride * h];
                b.CopyPixels(px, stride, 0);

                // Rejilla de ~24×24 puntos sobre toda la imagen.
                int stepX = Math.Max(1, w / 24), stepY = Math.Max(1, h / 24);
                int visible = 0;
                byte r0 = 0, g0 = 0, b0 = 0;
                bool haveRef = false, varied = false;

                for (int y = 0; y < h; y += stepY)
                {
                    for (int x = 0; x < w; x += stepX)
                    {
                        int i = y * stride + x * 4;
                        if (px[i + 3] <= 10) continue;       // transparente
                        visible++;
                        if (!haveRef) { r0 = px[i + 2]; g0 = px[i + 1]; b0 = px[i]; haveRef = true; }
                        else if (Math.Abs(px[i + 2] - r0) > 6 || Math.Abs(px[i + 1] - g0) > 6 || Math.Abs(px[i] - b0) > 6) varied = true;
                    }
                }

                // Sin ningún píxel visible → vacío. Todos visibles e iguales → bloque liso (marcador de Steam/Epic).
                if (visible == 0) return false;
                int total = ((h + stepY - 1) / stepY) * ((w + stepX - 1) / stepX);
                if (!varied && visible == total) return false;
            }
            catch (System.Exception err) { Logger.Debug("Falló el muestreo del icono; se acepta tal cual", err); }

            return true;
        }

        /// <summary>Scale a small icon up to targetPx using WPF render pipeline (HighQuality).</summary>
        private static ImageSource? ScaleUpIcon(ImageSource src, int targetPx)
        {
            try
            {
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                    dc.DrawImage(src, new Rect(0, 0, targetPx, targetPx));
                var bmp = new RenderTargetBitmap(targetPx, targetPx, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(dv);
                bmp.Freeze();
                return bmp;
            }
            catch (System.Exception err) { Logger.Debug("Falló el escalado del icono; se usa el original", err); return src; }
        }

        private static readonly HashSet<string> ThumbnailExts = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".heic", ".avif", ".svg",
            ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".m4v", ".pdf"
        };

        /// <summary>true si para este archivo tiene sentido la miniatura del contenido (no solo el icono).</summary>
        private static bool WantsThumbnail(string path)
            => ThumbnailExts.Contains(Path.GetExtension(path) ?? string.Empty);

        private static ImageSource? LoadIconViaShellItemFactory(string path, int size)
        {
            try
            {
                int hr = SHCreateItemFromParsingName(path, IntPtr.Zero,
                    ref IID_IShellItemImageFactory, out IShellItemImageFactory? factory);
                if (hr != 0 || factory == null) return null;

                // Solo se piden MINIATURAS para imágenes/vídeo/PDF. Para el resto (exe, dll, msi, lnk…) se pide el
                // ICONO puro: la miniatura de un ejecutable con icono pequeño llega como un cuadro con marco y el
                // glifo diminuto en medio, y eso varía de un PC a otro (caché de miniaturas, versión de Windows).
                const int SIIGBF_RESIZETOFIT = 0x0;
                const int SIIGBF_ICONONLY    = 0x4;
                int flags = SIIGBF_RESIZETOFIT | (WantsThumbnail(path) ? 0 : SIIGBF_ICONONLY);
                hr = factory.GetImage(new SIZE { cx = size, cy = size }, flags, out IntPtr hBitmap);
                Marshal.ReleaseComObject(factory);
                if (hr != 0 || hBitmap == IntPtr.Zero) return null;

                var src = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap, IntPtr.Zero, Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                DeleteObject(hBitmap);
                src.Freeze();
                return src;
            }
            catch (System.Exception err) { Logger.Debug("Falló la conversión desde HBITMAP", err); return null; }
        }

        private static ImageSource? LoadViaExtractIconEx(string path, int iconIndex, bool jumbo)
        {
            try
            {
                if (jumbo)
                {
                    // SHIL_JUMBO = 0x4 — gives 256×256 when available
                    int hr2 = SHGetImageList(SHIL_JUMBO, ref IID_IImageList, out IImageList? imgList);
                    if (hr2 == 0 && imgList != null)
                    {
                        // Use SHGFI_SYSICONINDEX to get the system image-list index (not the icon handle)
                        SHFILEINFO fi = new();
                        SHGetFileInfo(path, 0, out fi, (uint)Marshal.SizeOf<SHFILEINFO>(),
                            SHGFI_SYSICONINDEX | SHGFI_LARGEICON);
                        if (fi.iIcon >= 0)
                        {
                            int hr3 = imgList.GetIcon(fi.iIcon, ILD_TRANSPARENT, out IntPtr hIcon);
                            if (hr3 == 0 && hIcon != IntPtr.Zero)
                            {
                                var bmp = Imaging.CreateBitmapSourceFromHIcon(
                                    hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                                DestroyIcon(hIcon);
                                bmp.Freeze();
                                return bmp;
                            }
                        }
                    }
                }

                // Regular ExtractIconEx (large = 32px), try up to 3 icon indices
                for (int idx = iconIndex; idx <= iconIndex + 2; idx++)
                {
                    IntPtr[] hLarge = new IntPtr[1];
                    IntPtr[] hSmall = new IntPtr[1];
                    int count = ExtractIconEx(path, idx, hLarge, hSmall, 1);
                    if (count > 0 && hLarge[0] != IntPtr.Zero)
                    {
                        var bmp = Imaging.CreateBitmapSourceFromHIcon(
                            hLarge[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        DestroyIcon(hLarge[0]);
                        if (hSmall[0] != IntPtr.Zero) DestroyIcon(hSmall[0]);
                        bmp.Freeze();
                        return bmp;
                    }
                }
            }
            catch (System.Exception err) { Logger.Debug("Falló la extracción de icono del shell", err); }
            return null;
        }

        private static ImageSource? LoadViaSHGetFileInfo(string path)
        {
            try
            {
                SHFILEINFO info = new();
                IntPtr hr = SHGetFileInfo(path, 0, out info,
                    (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);
                if (hr != IntPtr.Zero && info.hIcon != IntPtr.Zero)
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(
                        info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    DestroyIcon(info.hIcon);
                    return src;
                }
            }
            catch (System.Exception err) { Logger.Debug("Falló el icono vía SHGetFileInfo", err); }
            return null;
        }

        private static ImageSource? LoadSiblingIco(string exePath)
        {
            try
            {
                if (!File.Exists(exePath)) return null;
                string dir  = Path.GetDirectoryName(exePath)!;
                string stem = Path.GetFileNameWithoutExtension(exePath);
                var candidates = new[]
                {
                    Path.Combine(dir, stem + ".ico"),
                    Path.Combine(dir, "icon.ico"),
                    Path.Combine(dir, "app.ico"),
                };
                foreach (var f in candidates)
                {
                    if (!File.Exists(f)) continue;
                    using var stream = File.OpenRead(f);
                    var img = new System.Windows.Media.Imaging.BitmapImage();
                    img.BeginInit();
                    img.StreamSource   = stream;
                    img.CacheOption    = BitmapCacheOption.OnLoad;
                    img.DecodePixelWidth = 128;
                    img.EndInit();
                    img.Freeze();
                    return img;
                }
            }
            catch (System.Exception err) { Logger.Debug("Falló la carga del .ico hermano", err); }
            return null;
        }

        private static ImageSource FallbackIcon()
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x77)),
                    new Pen(Brushes.SlateGray, 1), new Rect(4, 4, 56, 56));
                dc.DrawText(new FormattedText("?",
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 32, Brushes.White,
                    VisualTreeHelper.GetDpi(dv).PixelsPerDip),
                    new Point(22, 12));
            }
            var bmp = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        // ── Native API (solo iconos) ───────────────────────────────────────────
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        private const uint SHGFI_ICON       = 0x100;
        private const uint SHGFI_LARGEICON  = 0x000;
        private const uint SHGFI_SYSICONINDEX = 0x4000;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x10;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
        private const int  SHIL_JUMBO       = 0x4;
        private const uint ILD_TRANSPARENT  = 0x1;

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHGetFileInfo(string path, uint attr,
            out SHFILEINFO psfi, uint cbfi, uint flags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? ppv);

        [DllImport("shell32.dll")]
        private static extern int SHGetImageList(int iImageList, ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IImageList? ppv);

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern int ExtractIconEx(string lpszFile, int nIconIndex,
            IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, int nIcons);

        private static Guid IID_IShellItemImageFactory = new("BCC18B79-BA16-442F-80C4-8A59C30C463B");
        private static Guid IID_IImageList             = new("46EB5926-582E-4017-9FDF-E8998DAA0950");

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx, cy; }

        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE sizel, int flags, out IntPtr phbm);
        }

        [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IImageList
        {
            [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, out int pi);
            [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, out int pi);
            [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
            [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, out int pi);
            [PreserveSig] int Draw(IntPtr pimldp);
            [PreserveSig] int Remove(int i);
            [PreserveSig] int GetIcon(int i, uint flags, out IntPtr picon);
            // (remaining methods omitted — we only need GetIcon)
        }

        [DllImport("gdi32.dll")]  private static extern bool DeleteObject(IntPtr hObj);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);

        // ── IShellLink / IPersistFile — for reading .lnk icon location ────────
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile,
                         int cch, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath,
                                 int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport, Guid("0000010B-0000-0000-C000-000000000046"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPersistFile
        {
            void GetClassID(out Guid pClassID);
            void IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, int dwMode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, bool fRemember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }
    }
}
