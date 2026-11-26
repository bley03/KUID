using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>
    /// Reproduce un GIF animado cambiando de fotograma según el retardo de cada uno. Cumple las mismas reglas de ahorro que las
    /// partículas (<see cref="FxThrottle"/>): se detiene si una ventana maximizada tapa el escritorio, si el usuario lleva rato ausente
    /// o si el perfil de rendimiento no permite animaciones, y respeta el ritmo reducido con batería.
    /// </summary>
    internal sealed class GifPlayer
    {
        private readonly Visual _owner;
        private readonly Action<BitmapSource> _show;
        private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
        private GifSequence? _seq;
        private int _index;
        private bool _active;

        public GifPlayer(Visual owner, Action<BitmapSource> show)
        {
            _owner = owner;
            _show = show;
            _timer.Tick += OnTick;
        }

        public bool IsRunning => _active;

        public void Start(GifSequence sequence)
        {
            Stop();
            _seq = sequence;
            _index = 0;
            _show(sequence.Frames[0]);
            if (sequence.Frames.Length < 2) return;

            _active = true;
            FxThrottle.Acquire();
            FxThrottle.Changed += Reevaluate;
            Reevaluate();
        }

        public void Stop()
        {
            _timer.Stop();
            if (!_active) return;
            _active = false;
            FxThrottle.Changed -= Reevaluate;
            FxThrottle.Release();
        }

        private void Reevaluate()
        {
            bool run = _active && !FxThrottle.Paused && !FxThrottle.IsCovered(_owner);
            if (run) { if (!_timer.IsEnabled) Schedule(); }
            else _timer.Stop();
        }

        private void Schedule()
        {
            if (_seq == null) return;
            double ms = Math.Max(_seq.DelaysMs[_index], FxThrottle.MinFrameSeconds * 1000);
            _timer.Interval = TimeSpan.FromMilliseconds(ms);
            _timer.Start();
        }

        private void OnTick(object? sender, EventArgs e)
        {
            _timer.Stop();
            if (_seq == null || !_active) return;
            _index = (_index + 1) % _seq.Frames.Length;
            _show(_seq.Frames[_index]);
            Schedule();
        }
    }
}
