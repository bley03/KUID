using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Animation;
using KUID.Services;

namespace KUID.Views
{
    public partial class FencePanel
    {
        // Panels que este panel empujó al desenrollarse: (posición original, posición a la que se llevó).
        private readonly Dictionary<FencePanel, (double From, double To)> _pushed = new();
        private const double PushGap = 8;

        /// <summary>
        /// Al desenrollar el panel a mano, desplaza hacia abajo los panels que quedarían tapados
        /// (en cascada: si el empujado a su vez tapa a otro, también lo baja).
        /// </summary>
        private void PushPanelsBelow()
        {
            if (!IsLoaded || !FenceManager.Instance.Settings.PushPanelsOnExpand) return;
            double screenBottom = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
            double myLeft = Left, myRight = Left + Width;
            double myTop = Top, myBottom = Top + _expandedHeight;

            var obstacles = new List<Rect> { new Rect(myLeft, myTop, Math.Max(1, Width), Math.Max(1, _expandedHeight)) };

            var below = FenceManager.Instance.Fences
                .Where(f => !ReferenceEquals(f, this) && f.IsVisible && f.Top >= myTop + 4)
                .OrderBy(f => f.Top)
                .ToList();

            foreach (var f in below)
            {
                double fh = f.ActualHeight > 0 ? f.ActualHeight : f.Height;
                var rect = new Rect(f.Left, f.Top, Math.Max(1, f.ActualWidth > 0 ? f.ActualWidth : f.Width), Math.Max(1, fh));

                // El obstáculo más bajo que realmente se solapa con él
                double needTop = double.NaN;
                foreach (var o in obstacles)
                {
                    bool overlapX = rect.Left < o.Right - 6 && rect.Right > o.Left + 6;
                    bool overlapY = rect.Top < o.Bottom && rect.Bottom > o.Top;
                    if (overlapX && overlapY)
                        needTop = double.IsNaN(needTop) ? o.Bottom + PushGap : Math.Max(needTop, o.Bottom + PushGap);
                }
                if (double.IsNaN(needTop)) continue;
                if (f.IsLocked) continue;                               // un panel bloqueado no se mueve
                if (needTop + fh > screenBottom) continue;              // no sacarlo de la pantalla

                double from = f.Top;
                if (_pushed.TryGetValue(f, out var prev)) from = prev.From;   // conserva la posición original
                _pushed[f] = (from, needTop);
                f.AnimateTopTo(needTop);
                obstacles.Add(new Rect(f.Left, needTop, rect.Width, rect.Height));
            }
        }

        /// <summary>Al enrollar de nuevo, devuelve a su sitio los panels que se empujaron (si no se movieron a mano).</summary>
        private void RestorePushedPanels()
        {
            foreach (var kv in _pushed.ToList())
            {
                var f = kv.Key; var (from, to) = kv.Value;
                if (f.IsVisible && !f.IsLocked && Math.Abs(f.Top - to) < 3)
                    f.AnimateTopTo(from);
            }
            _pushed.Clear();
        }

        private void AnimateTopTo(double target)
        {
            BeginAnimation(TopProperty, null);
            var a = new DoubleAnimation(Top, target, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            a.Completed += (_, _) =>
            {
                BeginAnimation(TopProperty, null);
                Top = target;
                FenceManager.Instance.SaveLayout();
            };
            BeginAnimation(TopProperty, a);
        }
    }
}
