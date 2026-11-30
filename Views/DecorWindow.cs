using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>
    /// Un objeto decorativo suelto en el escritorio: ventana transparente sin barra, fuera de Alt+Tab y en la capa del escritorio.
    /// La ventana se ajusta al DIBUJO visible (se recortan los márgenes transparentes del PNG) más un margen para los tiradores.
    ///  • Arrastrar: mover (se alinea con otros objetos y paneles; Alt = sin alinear)
    ///  • Tirador cuadrado (esquina del dibujo): tamaño · Tirador redondo (arriba): rotación (Mayús = de 15° en 15°)
    ///  • Ctrl + rueda: tamaño · Mayús + rueda: rotación (Alt = pasos de 1°)
    ///  • Clic derecho: tamaño en %, rotación en grados, reflejar, opacidad, bloquear, duplicar, eliminar
    /// </summary>
    internal sealed class DecorWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;
        private static readonly IntPtr HWND_BOTTOM = new(1);

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        private const double Pad = 26;              // margen alrededor del dibujo para los tiradores
        private const double SnapThreshold = 8;     // distancia (px) a la que se «pega» a otros objetos o paneles
        private const double MinScale = 0.05, MaxScale = 8.0;

        private enum DragMode { None, Move, Resize, Rotate }

        private readonly DecorItem _item;
        private readonly DecorManager _mgr;
        private readonly Image _img = new();
        private readonly Canvas _canvas = new();
        private readonly Border _resizeHandle;
        private readonly Border _rotateHandle;
        private readonly ScaleTransform _flip = new(1, 1);
        private readonly RotateTransform _rotation = new();
        private readonly ScaleTransform _animScale = new(1, 1);   // animación «Pulse»
        private readonly RotateTransform _animRot = new();        // animación «Sway»
        private readonly TranslateTransform _animMove = new();    // animación «Float»
        private bool _animThrottled;
        private readonly Rect _art;                 // dibujo visible, en DIP, relativo a la imagen completa
        private readonly DispatcherTimer _hideTimer;

        private DragMode _mode = DragMode.None;
        private Point _startMouse;
        private double _startCX, _startCY, _startScale, _startDist;
        private MenuItem? _sizeMenu, _rotMenu, _lockItem;
        private GifPlayer? _player;

        public DecorWindow(DecorItem item, DecorManager manager)
        {
            _item = item;
            _mgr = manager;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = false;
            UseLayoutRounding = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Title = "KUID decoración";

            BitmapSource? full = SkinStore.Load(item.File, SkinStore.DecorKind);
            ContentBounds info = SkinStore.GetContentBounds(SkinStore.DecorKind, item.File);
            _art = info.Dip.IsEmpty || info.Dip.Width <= 0 || info.Dip.Height <= 0
                ? new Rect(0, 0, Math.Max(1, full?.Width ?? 1), Math.Max(1, full?.Height ?? 1))
                : info.Dip;

            GifSequence? anim = SkinStore.LoadAnimation(item.File, SkinStore.DecorKind);   // GIF animado, si lo es
            GifSequence? animShown = anim == null ? null : (info.Pixels.IsEmpty ? anim : anim.Cropped(info.Pixels));

            if (animShown != null)
            {
                _img.Source = animShown.Frames[0];
                _player = new GifPlayer(this, frame => _img.Source = frame);
            }
            else if (full != null)
            {
                BitmapSource shown = info.Pixels.IsEmpty ? full : new CroppedBitmap(full, info.Pixels);
                if (shown.CanFreeze) shown.Freeze();
                _img.Source = shown;
            }
            _img.Stretch = Stretch.Fill;               // el origen ya está recortado con la misma proporción
            _img.IsHitTestVisible = false;
            _img.RenderTransformOrigin = new Point(0.5, 0.5);
            RenderOptions.SetBitmapScalingMode(_img, BitmapScalingMode.HighQuality);
            var group = new TransformGroup();
            group.Children.Add(_flip);
            group.Children.Add(_rotation);
            group.Children.Add(_animScale);
            group.Children.Add(_animRot);
            group.Children.Add(_animMove);
            _img.RenderTransform = group;

            _resizeHandle = MakeHandle(Color.FromArgb(215, 255, 255, 255), Cursors.SizeNWSE, round: false);
            _rotateHandle = MakeHandle(Color.FromArgb(235, 59, 130, 246), Cursors.Hand, round: true);
            _resizeHandle.MouseLeftButtonDown += (s, e) => BeginHandleDrag(DragMode.Resize, (UIElement)s, e);
            _rotateHandle.MouseLeftButtonDown += (s, e) => BeginHandleDrag(DragMode.Rotate, (UIElement)s, e);
            foreach (Border h in new[] { _resizeHandle, _rotateHandle })
            {
                h.MouseMove += OnHandleMove;
                h.MouseLeftButtonUp += EndHandleDrag;
            }

            _canvas.Children.Add(_img);
            _canvas.Children.Add(_resizeHandle);
            _canvas.Children.Add(_rotateHandle);

            // Alfa 1/255: invisible, pero hace que TODA la ventana reciba el ratón (los píxeles 100 % transparentes lo dejan pasar).
            // Así el ratón no «sale» de la ventana al ir del dibujo a un tirador.
            Content = new Grid { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Children = { _canvas } };

            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _hideTimer.Tick += (_, _) =>
            {
                _hideTimer.Stop();
                if (_mode == DragMode.None) SetHandlesVisible(false);
            };
            MouseEnter += (_, _) => { _hideTimer.Stop(); if (!_item.Locked) SetHandlesVisible(true); };
            MouseLeave += (_, _) => { if (_mode == DragMode.None) _hideTimer.Start(); };

            ContextMenu = BuildMenu();
            ApplyLayout();
            ApplyGlow();
            SourceInitialized += OnSourceInitialized;
            Loaded += (_, _) => ApplyAnimation();
            Closed += (_, _) => StopAnimationNow(release: true);

            if (_player != null && animShown != null)
            {
                _player.Start(animShown);
                Closed += (_, _) => _player.Stop();
            }
        }

        /// <summary>Rectángulo (pantalla, DIP) del dibujo ya rotado, sin el margen de los tiradores.</summary>
        public Rect ArtRect => new(Left + Pad, Top + Pad, Math.Max(0, Width - 2 * Pad), Math.Max(0, Height - 2 * Pad));

        // ── Geometría ────────────────────────────────────────────────────────
        private static double Clamp(double v, double lo, double hi) => Math.Min(hi, Math.Max(lo, v));

        private void ApplyLayout()
        {
            double s = _item.Scale = Clamp(_item.Scale, MinScale, MaxScale);
            double w = _art.Width * s, h = _art.Height * s;
            double rad = _item.Rotation * Math.PI / 180, cos = Math.Cos(rad), sin = Math.Sin(rad);

            double W = w * Math.Abs(cos) + h * Math.Abs(sin) + 2 * Pad;
            double H = w * Math.Abs(sin) + h * Math.Abs(cos) + 2 * Pad;

            Width = W; Height = H;
            Left = _item.CX - W / 2;
            Top  = _item.CY - H / 2;

            _canvas.Width = W; _canvas.Height = H;
            _img.Width = w; _img.Height = h;
            Canvas.SetLeft(_img, (W - w) / 2);
            Canvas.SetTop(_img, (H - h) / 2);
            _flip.ScaleX = _item.FlipH ? -1 : 1;
            _flip.ScaleY = _item.FlipV ? -1 : 1;
            _rotation.Angle = _item.Rotation;
            _img.Opacity = _item.Opacity;

            // Tiradores pegados al dibujo: esquina inferior derecha (tamaño) y centro de arriba, hacia fuera (rotación).
            double cx = W / 2, cy = H / 2;
            Point Rot(double x, double y) => new(cx + x * cos - y * sin, cy + x * sin + y * cos);
            Point corner = Rot(w / 2, h / 2);
            Point top = Rot(0, -(h / 2 + 15));
            Canvas.SetLeft(_resizeHandle, corner.X - _resizeHandle.Width / 2);
            Canvas.SetTop(_resizeHandle, corner.Y - _resizeHandle.Height / 2);
            Canvas.SetLeft(_rotateHandle, top.X - _rotateHandle.Width / 2);
            Canvas.SetTop(_rotateHandle, top.Y - _rotateHandle.Height / 2);
        }

        private static Border MakeHandle(Color fill, Cursor cursor, bool round) => new()
        {
            Width = 16, Height = 16,
            Background = new SolidColorBrush(fill),
            BorderBrush = new SolidColorBrush(Color.FromArgb(220, 15, 15, 15)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(round ? 8 : 4),
            Cursor = cursor,
            Visibility = Visibility.Collapsed
        };

        private void SetHandlesVisible(bool visible)
        {
            Visibility v = visible && !_item.Locked && !PassThrough ? Visibility.Visible : Visibility.Collapsed;
            _resizeHandle.Visibility = v;
            _rotateHandle.Visibility = v;
        }

        // ── Aplicar cambios del modelo (tamaño, rotación, animación, resplandor, clic a través…) ──
        public void Refresh()
        {
            ApplyLayout();
            ApplyGlow();
            ApplyClickThrough();
            ApplyAnimation();
            SetHandlesVisible(false);
        }

        // El objeto deja pasar los clics (a los iconos o aplicaciones que tape) salvo que se esté editando: modo edición o Ctrl.
        // Un objeto marcado «clic a través» nunca recibe el ratón.
        private bool PassThrough => _item.ClickThrough || !_mgr.Interactive;

        /// <summary>True mientras se arrastra, gira o redimensiona: en ese momento no se cambia el estilo de la ventana.</summary>
        public bool IsEditing => _mode != DragMode.None;

        /// <summary>Recoloca la ventana según el centro del objeto (la usa el administrador cuando el panel al que está pegado se mueve).</summary>
        public void SyncPosition()
        {
            Left = _item.CX - Width / 2;
            Top  = _item.CY - Height / 2;
        }

        public void UpdateInteractivity()
        {
            if (IsEditing) return;
            ApplyClickThrough();
            if (PassThrough) SetHandlesVisible(false);
        }

        private void ApplyClickThrough()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, PassThrough ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT);
        }

        /// <summary>Resplandor sin dirección (profundidad 0): no cambia al girar el objeto. Con GIF animado se desactiva (repintaría el efecto en cada cuadro).</summary>
        private void ApplyGlow()
        {
            if (_item.GlowBlur < 0.5 || _player != null) { _img.Effect = null; return; }
            Color c = Colors.White;
            try { c = (Color)ColorConverter.ConvertFromString(AnimationThemes.NormalizeColor(_item.GlowColor).Length > 0 ? AnimationThemes.NormalizeColor(_item.GlowColor) : "#FFFFFF"); }
            catch { /* color inválido: blanco */ }
            _img.Effect = new DropShadowEffect
            {
                Color = c,
                BlurRadius = Math.Min(24, _item.GlowBlur),
                ShadowDepth = 0,
                Opacity = Clamp(_item.GlowOpacity, 0, 1)
            };
        }

        // ── Animación del objeto (flotar / balanceo / latido) ────────────────
        // Mismas reglas de ahorro que las partículas: se detiene si una ventana maximizada tapa el escritorio, con el usuario ausente
        // o con un perfil de rendimiento sin animaciones, y se limita a 30 fps.
        private void ApplyAnimation()
        {
            StopAnimationNow(release: false);
            bool wants = _item.Anim is "Float" or "Sway" or "Pulse";

            if (wants && !_animThrottled)
            {
                _animThrottled = true;
                FxThrottle.Acquire();
                FxThrottle.Changed += OnAnimThrottle;
            }
            else if (!wants && _animThrottled)
            {
                _animThrottled = false;
                FxThrottle.Changed -= OnAnimThrottle;
                FxThrottle.Release();
            }
            if (wants) OnAnimThrottle();
        }

        private void OnAnimThrottle()
        {
            bool run = IsVisible && !FxThrottle.Paused && !FxThrottle.IsCovered(this);
            if (run) StartAnimationNow(); else StopAnimationNow(release: false);
        }

        private void StartAnimationNow()
        {
            StopAnimationNow(release: false);
            double speed = Clamp(_item.AnimSpeed, 0.25, 3), amount = Clamp(_item.AnimAmount, 0.2, 3);
            var duration = TimeSpan.FromSeconds(2.4 / speed);

            DoubleAnimation Make(double from, double to)
            {
                var a = new DoubleAnimation(from, to, duration)
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                Timeline.SetDesiredFrameRate(a, 30);
                return a;
            }

            switch (_item.Anim)
            {
                case "Float": _animMove.BeginAnimation(TranslateTransform.YProperty, Make(-5 * amount, 5 * amount)); break;
                case "Sway":  _animRot.BeginAnimation(RotateTransform.AngleProperty, Make(-4 * amount, 4 * amount)); break;
                case "Pulse":
                {
                    DoubleAnimation pulse = Make(1, 1 + 0.05 * amount);
                    _animScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
                    _animScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
                    break;
                }
            }
        }

        private void StopAnimationNow(bool release)
        {
            _animMove.BeginAnimation(TranslateTransform.YProperty, null);
            _animRot.BeginAnimation(RotateTransform.AngleProperty, null);
            _animScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _animScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _animMove.Y = 0; _animRot.Angle = 0; _animScale.ScaleX = 1; _animScale.ScaleY = 1;

            if (release && _animThrottled)
            {
                _animThrottled = false;
                FxThrottle.Changed -= OnAnimThrottle;
                FxThrottle.Release();
            }
        }

        // ── Capa del escritorio ──────────────────────────────────────────────
        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | (PassThrough ? WS_EX_TRANSPARENT : 0));
            PinToBottom();
        }

        // Solo al crearse: se coloca en la capa del escritorio (bajo las ventanas normales). Después NO se vuelve a hundir:
        // quien se hunde son los paneles (DecorManager.RaiseAbovePanels), así el objeto queda por encima de ellos.
        private void PinToBottom()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
                SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        private void Persist()
        {
            _mgr.Changed();
            _mgr.RaiseAbovePanels();
        }

        // ── Ratón: mover ─────────────────────────────────────────────────────
        private Point MouseScreen()
        {
            Point p = Mouse.GetPosition(this);
            return new Point(Left + p.X, Top + p.Y);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (_item.Locked || e.Handled) return;

            _mode = DragMode.Move;
            _startMouse = MouseScreen();
            _startCX = _item.CX; _startCY = _item.CY;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_mode != DragMode.Move) return;

            Point m = MouseScreen();
            double cx = _startCX + (m.X - _startMouse.X);
            double cy = _startCY + (m.Y - _startMouse.Y);

            if ((Keyboard.Modifiers & ModifierKeys.Alt) == 0)
            {
                var art = new Rect(cx - (Width - 2 * Pad) / 2, cy - (Height - 2 * Pad) / 2, Width - 2 * Pad, Height - 2 * Pad);
                (double dx, double dy) = SnapDelta(art, _mgr.GetSnapRects(this));
                cx += dx; cy += dy;
            }

            _item.CX = cx; _item.CY = cy;
            ApplyLayout();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_mode != DragMode.Move) return;

            _mode = DragMode.None;
            ReleaseMouseCapture();
            _mgr.AutoAttach(_item);          // cerca de un panel (o encima) → se pega y lo sigue; lejos → libre
            Persist();
        }

        /// <summary>Corrección mínima para que un borde o el centro del objeto coincida con los de otro rectángulo (si está a menos de 8 px).</summary>
        private static (double dx, double dy) SnapDelta(Rect me, List<Rect> others)
        {
            double bestX = SnapThreshold + 1, bestY = SnapThreshold + 1, dx = 0, dy = 0;
            double[] mx = { me.Left, me.Left + me.Width / 2, me.Right };
            double[] my = { me.Top, me.Top + me.Height / 2, me.Bottom };

            foreach (Rect o in others)
            {
                double[] tx = { o.Left, o.Left + o.Width / 2, o.Right };
                double[] ty = { o.Top, o.Top + o.Height / 2, o.Bottom };

                foreach (double a in mx)
                    foreach (double b in tx)
                        if (Math.Abs(b - a) < Math.Abs(bestX)) { bestX = b - a; dx = b - a; }

                foreach (double a in my)
                    foreach (double b in ty)
                        if (Math.Abs(b - a) < Math.Abs(bestY)) { bestY = b - a; dy = b - a; }
            }

            return (Math.Abs(bestX) <= SnapThreshold ? dx : 0, Math.Abs(bestY) <= SnapThreshold ? dy : 0);
        }

        // ── Ratón: tiradores ─────────────────────────────────────────────────
        private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private void BeginHandleDrag(DragMode mode, UIElement handle, MouseButtonEventArgs e)
        {
            if (_item.Locked) return;
            _mode = mode;
            _startScale = _item.Scale;
            _startDist = Math.Max(4, Distance(MouseScreen(), new Point(_item.CX, _item.CY)));
            handle.CaptureMouse();
            e.Handled = true;
        }

        private void OnHandleMove(object sender, MouseEventArgs e)
        {
            if (_mode != DragMode.Resize && _mode != DragMode.Rotate) return;

            var center = new Point(_item.CX, _item.CY);
            Point m = MouseScreen();

            if (_mode == DragMode.Resize)
            {
                _item.Scale = Clamp(_startScale * Distance(m, center) / _startDist, MinScale, MaxScale);
            }
            else
            {
                double ang = Math.Atan2(m.Y - center.Y, m.X - center.X) * 180 / Math.PI + 90;   // 0° = tirador arriba
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) ang = Math.Round(ang / 15) * 15;
                _item.Rotation = NormalizeAngle(ang);
            }
            ApplyLayout();
        }

        private void EndHandleDrag(object sender, MouseButtonEventArgs e)
        {
            if (_mode != DragMode.Resize && _mode != DragMode.Rotate) return;
            ((UIElement)sender).ReleaseMouseCapture();
            _mode = DragMode.None;
            Persist();
        }

        private static double NormalizeAngle(double deg)
        {
            double a = deg % 360;
            return a > 180 ? a - 360 : a <= -180 ? a + 360 : a;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_item.Locked) return;

            ModifierKeys mods = Keyboard.Modifiers;
            if ((mods & ModifierKeys.Control) != 0)
            {
                _item.Scale = Clamp(_item.Scale * (e.Delta > 0 ? 1.05 : 1 / 1.05), MinScale, MaxScale);
            }
            else if ((mods & ModifierKeys.Shift) != 0)
            {
                double step = (mods & ModifierKeys.Alt) != 0 ? 1 : 5;
                _item.Rotation = NormalizeAngle(_item.Rotation + (e.Delta > 0 ? step : -step));
            }
            else return;

            ApplyLayout();
            Persist();
            e.Handled = true;
        }

        // ── Menú contextual ──────────────────────────────────────────────────
        private MenuItem Item(string header, Action action)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => action();
            return mi;
        }

        private void SetScalePercent(double percent)
        {
            _item.Scale = Clamp(percent / 100.0, MinScale, MaxScale);
            ApplyLayout();
            Persist();
        }

        private void SetRotation(double degrees)
        {
            _item.Rotation = NormalizeAngle(degrees);
            ApplyLayout();
            Persist();
        }

        private ContextMenu BuildMenu()
        {
            var menu = new ContextMenu();
            menu.Opened += (_, _) => KUID.Services.OutsideClickCloser.Watch(menu);   // ventana sin foco: cierra al pulsar fuera

            _lockItem = Item("", () =>
            {
                _item.Locked = !_item.Locked;
                SetHandlesVisible(false);
                _mgr.Changed();
            });

            _sizeMenu = new MenuItem();
            foreach (int pct in new[] { 25, 50, 75, 100, 150, 200 })
            {
                int value = pct;
                _sizeMenu.Items.Add(Item(pct + " %", () => SetScalePercent(value)));
            }
            _sizeMenu.Items.Add(new Separator());
            _sizeMenu.Items.Add(Item("Personalizado...", () =>
            {
                string? text = PromptDialog.Ask("Tamaño del objeto", "Tamaño en porcentaje (5 a 800):", $"{_item.Scale * 100:0}");
                if (PromptDialog.TryParseNumber(text, out double pct)) SetScalePercent(pct);
            }));

            _rotMenu = new MenuItem();
            foreach (int deg in new[] { 0, 90, 180, -90 })
            {
                int value = deg;
                _rotMenu.Items.Add(Item(deg + "°", () => SetRotation(value)));
            }
            _rotMenu.Items.Add(new Separator());
            _rotMenu.Items.Add(Item("Personalizada...", () =>
            {
                string? text = PromptDialog.Ask("Rotación del objeto", "Grados (positivo = sentido horario):", $"{_item.Rotation:0}");
                if (PromptDialog.TryParseNumber(text, out double deg)) SetRotation(deg);
            }));

            var opacity = new MenuItem { Header = "Opacidad" };
            foreach (int pct in new[] { 100, 75, 50, 25 })
            {
                int value = pct;
                opacity.Items.Add(Item(pct + " %", () => { _item.Opacity = value / 100.0; ApplyLayout(); _mgr.Changed(); }));
            }

            menu.Items.Add(_lockItem);
            menu.Items.Add(_sizeMenu);
            menu.Items.Add(_rotMenu);
            menu.Items.Add(Item("Reflejar horizontalmente", () => { _item.FlipH = !_item.FlipH; ApplyLayout(); _mgr.Changed(); }));
            menu.Items.Add(Item("Reflejar verticalmente", () => { _item.FlipV = !_item.FlipV; ApplyLayout(); _mgr.Changed(); }));
            menu.Items.Add(opacity);
            menu.Items.Add(Item("Personalizar... (animación, resplandor, ajustes finos)", () => DecorationWindow.ShowObject(_item)));
            menu.Items.Add(Item("Duplicar", () => _mgr.Duplicate(_item)));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Eliminar del escritorio", () => _mgr.Remove(_item)));

            menu.Opened += (_, _) =>
            {
                _lockItem!.Header = _item.Locked ? "Desbloquear (permitir mover)" : "Bloquear posición";
                _sizeMenu!.Header = $"Tamaño ({_item.Scale * 100:0} %)";
                _rotMenu!.Header = $"Rotación ({_item.Rotation:0}°)";
            };
            return menu;
        }
    }
}
