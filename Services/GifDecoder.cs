using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KUID.Services
{
    /// <summary>Un GIF animado ya descompuesto en fotogramas COMPLETOS (con la transparencia y los métodos de descarte aplicados).</summary>
    public sealed class GifSequence
    {
        public BitmapSource[] Frames { get; }
        public int[] DelaysMs { get; }

        public GifSequence(BitmapSource[] frames, int[] delaysMs)
        {
            Frames = frames;
            DelaysMs = delaysMs;
        }

        /// <summary>Misma animación recortada a una zona (los fotogramas comparten memoria con el original).</summary>
        public GifSequence Cropped(Int32Rect pixels)
        {
            BitmapSource[] cropped = Frames.Select(f =>
            {
                var c = new CroppedBitmap(f, pixels);
                c.Freeze();
                return (BitmapSource)c;
            }).ToArray();
            return new GifSequence(cropped, DelaysMs);
        }
    }

    /// <summary>
    /// Decodifica GIF animados. WPF no los anima solo: cada cuadro de un GIF guarda solo la zona que cambia, así que hay que
    /// reconstruir los fotogramas completos. Límites para no comerse la memoria: máx. 400 fotogramas y ~20 millones de píxeles
    /// en total (≈ 80 MB); si no caben se reduce la resolución (hasta 1/4) y, si aún así no caben, se muestra el primer cuadro estático.
    /// </summary>
    public static class GifDecoder
    {
        private const int MaxFrames = 400;
        private const double PixelBudget = 20_000_000;

        public static GifSequence? Decode(string path)
        {
            try
            {
                var decoder = new GifBitmapDecoder(new Uri(path), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                int n = decoder.Frames.Count;
                if (n < 2 || n > MaxFrames) return null;

                int logicalW = Meta(decoder.Metadata, "/logscrdesc/Width", decoder.Frames[0].PixelWidth);
                int logicalH = Meta(decoder.Metadata, "/logscrdesc/Height", decoder.Frames[0].PixelHeight);
                if (logicalW < 1 || logicalH < 1) return null;

                double scale = Math.Min(1.0, Math.Sqrt(PixelBudget / ((double)logicalW * logicalH * n)));
                if (scale < 0.25) return null;

                int pw = Math.Max(1, (int)Math.Round(logicalW * scale));
                int ph = Math.Max(1, (int)Math.Round(logicalH * scale));
                double dpiX = 96.0 * pw / logicalW, dpiY = 96.0 * ph / logicalH;   // el tamaño en DIP sigue siendo el original
                var full = new Rect(0, 0, logicalW, logicalH);

                var frames = new BitmapSource[n];
                var delays = new int[n];
                BitmapSource? last = null, prevBase = null;
                Rect prevRect = Rect.Empty;
                int prevDisposal = 0;

                for (int i = 0; i < n; i++)
                {
                    BitmapFrame fr = decoder.Frames[i];
                    var md = fr.Metadata as BitmapMetadata;
                    int left = Meta(md, "/imgdesc/Left", 0), top = Meta(md, "/imgdesc/Top", 0);
                    int disposal = Meta(md, "/grctlext/Disposal", 0);
                    int delay = Meta(md, "/grctlext/Delay", 10) * 10;
                    delays[i] = delay <= 10 ? 100 : Math.Max(20, delay);              // como los navegadores: 0–10 ms → 100 ms

                    BitmapSource? baseImg = i == 0 ? null : (prevDisposal == 3 ? prevBase : last);

                    var rtb = new RenderTargetBitmap(pw, ph, dpiX, dpiY, PixelFormats.Pbgra32);
                    var dv = new DrawingVisual();
                    using (DrawingContext dc = dv.RenderOpen())
                    {
                        if (baseImg != null)
                        {
                            if (prevDisposal == 2 && !prevRect.IsEmpty)
                            {
                                // «Restaurar al fondo»: se borra la zona que ocupó el cuadro anterior.
                                dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(prevRect)));
                                dc.DrawImage(baseImg, full);
                                dc.Pop();
                            }
                            else
                            {
                                dc.DrawImage(baseImg, full);
                            }
                        }
                        dc.DrawImage(fr, new Rect(left, top, fr.PixelWidth, fr.PixelHeight));
                    }
                    rtb.Render(dv);
                    rtb.Freeze();

                    frames[i] = rtb;
                    prevBase = baseImg;
                    last = rtb;
                    prevRect = new Rect(left, top, fr.PixelWidth, fr.PixelHeight);
                    prevDisposal = disposal;
                }

                return new GifSequence(frames, delays);
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo decodificar el GIF animado (se mostrará el primer cuadro).", ex);
                return null;
            }
        }

        private static int Meta(BitmapMetadata? md, string query, int fallback)
        {
            try
            {
                if (md != null && md.ContainsQuery(query))
                    return Convert.ToInt32(md.GetQuery(query));
            }
            catch { /* metadato ausente o con otro formato */ }
            return fallback;
        }
    }
}
