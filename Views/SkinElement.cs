using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>
    /// Dibuja la imagen (o GIF animado) de fondo/marco de un panel. Modos:
    ///  Stretch (llena el panel) · Slice (marco de 9 cortes) · Fit (centrada, sin deformar) · Cover (llena sin deformar, recorta lo que sobre)
    ///  · Tile (mosaico). Ajustes: zoom, desplazamiento X/Y, margen interior y reflejo horizontal.
    /// Es estática salvo que sea un GIF: solo se vuelve a dibujar al cambiar de tamaño, de configuración o de fotograma.
    /// </summary>
    internal sealed class SkinElement : FrameworkElement
    {
        private ImageSource? _src;
        private string _mode = "Stretch";
        private double _slice = 24;
        private double _zoom = 1, _offX, _offY, _inset;
        private bool _flip;

        private GifPlayer? _player;
        private GifSequence? _sequence;

        public SkinElement()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            // Un GIF animado se detiene al salir del árbol visual (panel cerrado) y se reanuda al volver.
            Unloaded += (_, _) => _player?.Stop();
            Loaded += (_, _) => { if (_player != null && _sequence != null && !_player.IsRunning) _player.Start(_sequence); };
        }

        /// <summary>Zoom, desplazamiento (px), margen interior (px) y reflejo. Llamar antes de Configure.</summary>
        public void SetAdjust(double zoom, double offsetX, double offsetY, double inset, bool flipH)
        {
            _zoom = zoom; _offX = offsetX; _offY = offsetY; _inset = inset; _flip = flipH;
        }

        /// <summary>Fondo/marco animado (GIF): cada fotograma se dibuja con el mismo modo.</summary>
        public void ConfigureAnimation(GifSequence sequence, string mode, double slicePixels, double opacity)
        {
            _player?.Stop();
            _mode = mode;
            _slice = slicePixels;
            Opacity = double.IsNaN(opacity) ? 1 : Math.Clamp(opacity, 0, 1);
            _sequence = sequence;
            _player = new GifPlayer(this, frame => { _src = frame; InvalidateVisual(); });
            _player.Start(sequence);
        }

        public void StopAnimation()
        {
            _player?.Stop();
            _player = null;
            _sequence = null;
        }

        public void Configure(ImageSource? source, string mode, double slicePixels, double opacity)
        {
            StopAnimation();
            _src = source;
            _mode = mode;
            _slice = slicePixels;
            Opacity = double.IsNaN(opacity) ? 1 : Math.Clamp(opacity, 0, 1);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_src == null) return;
            double w = ActualWidth, h = ActualHeight;
            if (w < 2 || h < 2) return;

            double dipW = _src.Width, dipH = _src.Height;
            if (dipW <= 0 || dipH <= 0) return;

            double inset = Math.Max(0, Math.Min(_inset, Math.Min(w, h) / 2 - 1));
            var area = new Rect(inset, inset, w - 2 * inset, h - 2 * inset);
            if (area.Width < 2 || area.Height < 2) return;

            // El recorte es fijo (el área útil); el desplazamiento y el reflejo mueven la imagen por debajo.
            dc.PushClip(new RectangleGeometry(area));
            dc.PushTransform(new TranslateTransform(_offX, _offY));
            if (_flip) dc.PushTransform(new ScaleTransform(-1, 1, area.X + area.Width / 2, area.Y + area.Height / 2));

            switch (_mode)
            {
                case "Fit":
                {
                    double k = Math.Min(area.Width / dipW, area.Height / dipH) * _zoom;
                    DrawCentered(dc, area, dipW * k, dipH * k);
                    break;
                }
                case "Cover":
                {
                    double k = Math.Max(area.Width / dipW, area.Height / dipH) * _zoom;
                    DrawCentered(dc, area, dipW * k, dipH * k);
                    break;
                }
                case "Tile":
                {
                    var brush = new ImageBrush(_src)
                    {
                        TileMode = TileMode.Tile,
                        ViewportUnits = BrushMappingMode.Absolute,
                        Viewport = new Rect(area.X, area.Y, dipW * _zoom, dipH * _zoom),
                        Stretch = Stretch.Fill
                    };
                    brush.Freeze();
                    dc.DrawRectangle(brush, null, area);
                    break;
                }
                case "Slice":
                    DrawSliced(dc, area, dipW, dipH);
                    break;
                default:
                    DrawCentered(dc, area, area.Width * _zoom, area.Height * _zoom);
                    break;
            }

            if (_flip) dc.Pop();
            dc.Pop();   // desplazamiento
            dc.Pop();   // recorte
        }

        private void DrawCentered(DrawingContext dc, Rect area, double rw, double rh) =>
            dc.DrawImage(_src, new Rect(area.X + (area.Width - rw) / 2, area.Y + (area.Height - rh) / 2, rw, rh));

        private void DrawSliced(DrawingContext dc, Rect area, double dipW, double dipH)
        {
            // El grosor del marco se indica en píxeles de la imagen; el Viewbox absoluto va en unidades independientes del DPI.
            double pxW = _src is BitmapSource bs && bs.PixelWidth > 0 ? bs.PixelWidth : dipW;
            double k = dipW / pxW;
            double srcPxW = dipW / k, srcPxH = dipH / k;

            double inset = Math.Clamp(_slice, 1, Math.Max(1, Math.Min(srcPxW, srcPxH) / 2 - 0.5));
            double di = Math.Min(inset, Math.Min(area.Width, area.Height) / 2);   // en pantalla: 1 px de la imagen = 1 unidad

            double[] sx = { 0, inset * k, dipW - inset * k, dipW };
            double[] sy = { 0, inset * k, dipH - inset * k, dipH };
            double[] dx = { area.X, area.X + di, area.Right - di, area.Right };
            double[] dy = { area.Y, area.Y + di, area.Bottom - di, area.Bottom };

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    double dw = dx[c + 1] - dx[c], dh = dy[r + 1] - dy[r];
                    double sw = sx[c + 1] - sx[c], sh = sy[r + 1] - sy[r];
                    if (dw <= 0 || dh <= 0 || sw <= 0 || sh <= 0) continue;

                    var brush = new ImageBrush(_src)
                    {
                        ViewboxUnits = BrushMappingMode.Absolute,
                        Viewbox = new Rect(sx[c], sy[r], sw, sh),
                        Stretch = Stretch.Fill
                    };
                    brush.Freeze();
                    dc.DrawRectangle(brush, null, new Rect(dx[c], dy[r], dw, dh));
                }
            }
        }
    }
}
