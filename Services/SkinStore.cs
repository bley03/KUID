using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KUID.Services
{
    /// <summary>
    /// Bibliotecas de imágenes de KUID: «Skins» (marcos y fondos de panel) y «Decor» (objetos decorativos).
    /// Al elegir una imagen se COPIA a la carpeta de datos con un nombre basado en su contenido: no se rompe si mueves o borras
    /// el original, y dos usos de la misma imagen comparten un único archivo y una única copia en memoria.
    /// Los layouts solo guardan el nombre del archivo.
    /// </summary>
    /// <summary>Zona visible de una imagen (sin los márgenes totalmente transparentes): en píxeles y en unidades independientes del DPI.</summary>
    public readonly record struct ContentBounds(Int32Rect Pixels, Rect Dip);

    public static class SkinStore
    {
        public const string SkinsKind = "Skins";
        public const string DecorKind = "Decor";

        public const long MaxFileBytes = 25L * 1024 * 1024;
        public const int  MaxPixels    = 8192;
        private const int MaxDecodeWidth = 2048;

        private static readonly string[] AllowedExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };
        private static readonly Dictionary<string, BitmapSource> Cache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, BitmapSource> ThumbCache = new(StringComparer.OrdinalIgnoreCase);

        public static string Folder => FolderFor(SkinsKind);
        public static string FolderFor(string kind) => Path.Combine(StorageService.RootFolder, kind);

        /// <summary>Copia la imagen a la biblioteca y devuelve su nombre de archivo, o null si no es válida.</summary>
        public static string? Import(string sourcePath, string kind = SkinsKind)
        {
            try
            {
                var fi = new FileInfo(sourcePath);
                if (!fi.Exists || fi.Length == 0 || fi.Length > MaxFileBytes) return null;

                string ext = fi.Extension.ToLowerInvariant();
                if (Array.IndexOf(AllowedExtensions, ext) < 0) return null;
                if (ext == ".gif" && fi.Length > 12L * 1024 * 1024) return null;   // los GIF animados se descomprimen en memoria: tope más estricto

                byte[] bytes = File.ReadAllBytes(sourcePath);
                using (var ms = new MemoryStream(bytes))
                {
                    var frame = BitmapFrame.Create(ms, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                    if (frame.PixelWidth < 1 || frame.PixelHeight < 1 || frame.PixelWidth > MaxPixels || frame.PixelHeight > MaxPixels)
                        return null;
                }

                string name = Convert.ToHexString(SHA256.HashData(bytes)).Substring(0, 12).ToLowerInvariant() + ext;
                string folder = FolderFor(kind);
                Directory.CreateDirectory(folder);
                string dest = Path.Combine(folder, name);
                if (!File.Exists(dest)) File.WriteAllBytes(dest, bytes);
                return name;
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo importar la imagen.", ex);
                return null;
            }
        }

        /// <summary>Solo se aceptan nombres de archivo sin ruta: un layout manipulado no puede apuntar fuera de la biblioteca.</summary>
        public static string SafeName(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return string.Empty;
            string n = fileName.Trim();
            return n == Path.GetFileName(n) && n.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? n : string.Empty;
        }

        /// <summary>Imagen ya decodificada y congelada (se comparte entre usos), o null si no existe o no se puede leer.</summary>
        public static BitmapSource? Load(string? fileName, string kind = SkinsKind)
        {
            string name = SafeName(fileName);
            if (name.Length == 0) return null;
            string key = kind + "/" + name;
            if (Cache.TryGetValue(key, out var cached)) return cached;

            // GIF animado: el «tamaño de la imagen» es el de su primer fotograma ya compuesto.
            GifSequence? anim = LoadAnimation(name, kind);
            if (anim != null) return anim.Frames[0];

            try
            {
                string path = Path.Combine(FolderFor(kind), name);
                if (!File.Exists(path)) return null;

                int pixelWidth = BitmapFrame.Create(new Uri(path), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth;

                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;            // no deja el archivo bloqueado
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.UriSource = new Uri(path);
                if (pixelWidth > MaxDecodeWidth) bi.DecodePixelWidth = MaxDecodeWidth;   // acota la memoria de imágenes enormes
                bi.EndInit();
                bi.Freeze();

                Cache[key] = bi;
                return bi;
            }
            catch (Exception ex)
            {
                Logger.Warn($"No se pudo cargar la imagen «{name}».", ex);
                return null;
            }
        }

        private static readonly Dictionary<string, GifSequence?> AnimCache = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>La animación de un GIF (compartida entre todos los usos), o null si no es GIF, no está animado o no cabe en los límites.</summary>
        public static GifSequence? LoadAnimation(string? fileName, string kind = SkinsKind)
        {
            string name = SafeName(fileName);
            if (name.Length == 0 || !name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) return null;

            string key = kind + "/" + name;
            if (AnimCache.TryGetValue(key, out var cached)) return cached;

            string path = Path.Combine(FolderFor(kind), name);
            GifSequence? seq = File.Exists(path) ? GifDecoder.Decode(path) : null;
            AnimCache[key] = seq;
            return seq;
        }

        private static readonly Dictionary<string, ContentBounds> BoundsCache = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Rectángulo que contiene todo lo que no es transparente (alfa &gt; 4/255). Sirve para que un objeto decorativo ocupe
        /// solo su dibujo y no los márgenes vacíos del PNG. Si la imagen no tiene transparencia o está vacía, devuelve la imagen completa.
        /// </summary>
        public static ContentBounds GetContentBounds(string kind, string fileName)
        {
            var src = Load(fileName, kind);
            if (src == null) return default;

            string key = kind + "/" + SafeName(fileName);
            if (BoundsCache.TryGetValue(key, out var cached)) return cached;

            var result = new ContentBounds(new Int32Rect(0, 0, src.PixelWidth, src.PixelHeight), new Rect(0, 0, src.Width, src.Height));
            try
            {
                // En un GIF animado se toma la UNIÓN de todos los fotogramas, para no recortar nunca la animación.
                GifSequence? seq = LoadAnimation(fileName, kind);
                IEnumerable<BitmapSource> frames = seq != null ? seq.Frames : new[] { src };

                int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
                var px = new byte[stride * h];
                int minX = w, minY = h, maxX = -1, maxY = -1;

                foreach (BitmapSource frame in frames)
                {
                    BitmapSource conv = frame.Format == PixelFormats.Bgra32 ? frame : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                    if (conv.PixelWidth != w || conv.PixelHeight != h) continue;
                    conv.CopyPixels(px, stride, 0);

                    for (int y = 0; y < h; y++)
                    {
                        int row = y * stride + 3;
                        for (int x = 0; x < w; x++)
                        {
                            if (px[row + x * 4] <= 4) continue;
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                    if (minX == 0 && minY == 0 && maxX == w - 1 && maxY == h - 1) break;   // ya es la imagen completa
                }

                if (maxX >= 0)
                {
                    double kx = src.Width / w, ky = src.Height / h;
                    result = new ContentBounds(
                        new Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1),
                        new Rect(minX * kx, minY * ky, (maxX - minX + 1) * kx, (maxY - minY + 1) * ky));
                }
            }
            catch (Exception ex)
            {
                Logger.Debug($"No se pudo calcular el contenido visible de «{fileName}».", ex);
            }

            BoundsCache[key] = result;
            return result;
        }

        /// <summary>Miniatura pequeña para las galerías (no carga la imagen completa).</summary>
        public static BitmapSource? LoadThumb(string kind, string fileName, int pixels = 128)
        {
            string name = SafeName(fileName);
            if (name.Length == 0) return null;
            string key = $"{kind}/{name}/{pixels}";
            if (ThumbCache.TryGetValue(key, out var cached)) return cached;

            try
            {
                string path = Path.Combine(FolderFor(kind), name);
                if (!File.Exists(path)) return null;

                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.UriSource = new Uri(path);
                bi.DecodePixelWidth = pixels;
                bi.EndInit();
                bi.Freeze();

                ThumbCache[key] = bi;
                return bi;
            }
            catch (Exception ex)
            {
                Logger.Debug($"Miniatura no disponible para «{name}».", ex);
                return null;
            }
        }

        /// <summary>Nombres de archivo de la biblioteca, los más recientes primero.</summary>
        public static IReadOnlyList<string> List(string kind)
        {
            try
            {
                string folder = FolderFor(kind);
                if (!Directory.Exists(folder)) return Array.Empty<string>();
                return new DirectoryInfo(folder).EnumerateFiles()
                    .Where(f => Array.IndexOf(AllowedExtensions, f.Extension.ToLowerInvariant()) >= 0)
                    .OrderByDescending(f => f.CreationTimeUtc)
                    .Select(f => f.Name)
                    .ToList();
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo listar la biblioteca de imágenes.", ex);
                return Array.Empty<string>();
            }
        }

        public static void Delete(string kind, string fileName)
        {
            string name = SafeName(fileName);
            if (name.Length == 0) return;
            try
            {
                string path = Path.Combine(FolderFor(kind), name);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) { Logger.Warn($"No se pudo borrar «{name}».", ex); }

            Cache.Remove(kind + "/" + name);
            BoundsCache.Remove(kind + "/" + name);
            AnimCache.Remove(kind + "/" + name);
            foreach (string k in ThumbCache.Keys.Where(k => k.StartsWith(kind + "/" + name + "/", StringComparison.OrdinalIgnoreCase)).ToList())
                ThumbCache.Remove(k);
        }
    }
}
