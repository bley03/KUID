using System;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>Recursos de marca compartidos (pantalla de carga y guía de inicio).</summary>
    internal static class BrandAssets
    {
        /// <summary>Logo de KUID en su mayor resolución (el .ico trae 16…256 px; WPF por defecto cogería el primer fotograma, borroso).
        /// Devuelve un BitmapSource congelado (válido desde cualquier hilo) o null si no se pudo cargar.</summary>
        public static BitmapSource? LoadLogo()
        {
            try
            {
                var info = Application.GetResourceStream(new Uri("pack://application:,,,/KUID.ico"));
                if (info?.Stream == null) return null;

                using var stream = info.Stream;
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                BitmapFrame? best = decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
                if (best == null) return null;

                best.Freeze();
                return best;
            }
            catch (Exception err)
            {
                Logger.Debug("No se pudo cargar el logo de KUID", err);
                return null;
            }
        }
    }
}
