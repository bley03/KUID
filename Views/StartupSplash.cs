using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>
    /// Pantalla de carga de KUID. Vive en SU PROPIO hilo (con su propio Dispatcher): mientras el hilo principal crea los paneles
    /// (trabajo que bloquea la interfaz), la animación del logo sigue fluida. Es autocontenida: no usa recursos de la aplicación.
    /// </summary>
    internal sealed class StartupSplash
    {
        private static readonly object Gate = new();
        private static StartupSplash? _current;
        private static readonly List<Action> AfterClosed = new();

        private Thread? _thread;
        private volatile StartupSplashWindow? _window;
        private readonly ManualResetEventSlim _ready = new(false);
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private bool _closed;

        /// <summary>Muestra la pantalla de carga y espera (máx. 2 s) a que pinte su primer fotograma. Null si no se pudo crear.</summary>
        public static StartupSplash? Start()
        {
            try
            {
                var splash = new StartupSplash();
                lock (Gate) _current = splash;
                splash._thread = new Thread(splash.Run) { IsBackground = true, Name = "KUID-Splash" };
                splash._thread.SetApartmentState(ApartmentState.STA);
                splash._thread.Start();
                splash._ready.Wait(TimeSpan.FromSeconds(2));
                return splash;
            }
            catch (Exception err)
            {
                Logger.Warn("No se pudo iniciar la pantalla de carga", err);
                lock (Gate) _current = null;
                return null;
            }
        }

        /// <summary>Ejecuta la acción en el hilo principal cuando la pantalla de carga ya se cerró (o ya, si no hay ninguna).
        /// Sirve para que la guía de bienvenida no aparezca encima del splash.</summary>
        public static void RunWhenClosed(Action action)
        {
            lock (Gate)
            {
                if (_current != null && !_current._closed) { AfterClosed.Add(action); return; }
            }
            action();
        }

        private void Run()
        {
            try
            {
                var window = new StartupSplashWindow();
                window.ContentRendered += (_, _) => _ready.Set();
                window.Closed += (_, _) => window.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                _window = window;
                window.Show();
                Dispatcher.Run();
            }
            catch (Exception err) { Logger.Warn("La pantalla de carga falló", err); }
            finally
            {
                _ready.Set();
                Release();
            }
        }

        private void Release()
        {
            List<Action> pending;
            lock (Gate)
            {
                _closed = true;
                if (ReferenceEquals(_current, this)) _current = null;
                pending = new List<Action>(AfterClosed);
                AfterClosed.Clear();
            }
            if (pending.Count == 0) return;

            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                foreach (var action in pending)
                {
                    try { action(); }
                    catch (Exception err) { Logger.Warn("Acción posterior a la pantalla de carga falló", err); }
                }
            }));
        }

        /// <summary>Cambia el texto de estado y avanza la barra (0…1). Seguro desde cualquier hilo.</summary>
        public void SetStatus(string text, double progress) => Post(w => w.SetStatus(text, progress));

        /// <summary>La carga terminó: la pantalla se cierra con una salida animada, sin quedarse menos de <paramref name="minVisibleMs"/> en total
        /// (si no, en un equipo rápido el logo parpadearía sin que se aprecie).</summary>
        public void Complete(int minVisibleMs = 1700)
        {
            int remaining = Math.Max(0, minVisibleMs - (int)_clock.ElapsedMilliseconds);
            Post(w => w.Finish(remaining));
        }

        private void Post(Action<StartupSplashWindow> action)
        {
            var window = _window;
            if (window == null) return;
            try
            {
                window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { action(window); }
                    catch (Exception err) { Logger.Debug("Pantalla de carga: la acción falló", err); }
                }));
            }
            catch (Exception err) { Logger.Debug("Pantalla de carga: no se pudo enviar la acción", err); }
        }
    }

    internal sealed class StartupSplashWindow : Window
    {
        private static readonly Color Blue   = Color.FromRgb(0x5B, 0x9C, 0xF6);
        private static readonly Color Violet = Color.FromRgb(0x7C, 0x5C, 0xFF);
        private const double BarWidth = 220;

        private readonly bool _animate = SystemParameters.ClientAreaAnimation;   // «Mostrar animaciones» de Windows
        private readonly ScaleTransform _cardScale = new(1, 1);
        private readonly ScaleTransform _hostScale = new(1, 1);
        private readonly ScaleTransform _breath = new(1, 1);
        private readonly RotateTransform _arcA = new(0);
        private readonly RotateTransform _arcB = new(0);
        private readonly TranslateTransform _shimmer = new(-1.5, 0);
        private readonly Grid _logoHost = new();
        private readonly List<TextBlock> _letters = new();
        private readonly TextBlock _tagline = new();
        private readonly TextBlock _status = new();
        private readonly Border _barFill = new();
        private bool _finishing;

        public StartupSplashWindow()
        {
            Width  = 428;
            Height = 348;
            WindowStyle           = WindowStyle.None;
            AllowsTransparency    = true;
            Background            = Brushes.Transparent;
            ResizeMode            = ResizeMode.NoResize;
            ShowInTaskbar         = false;
            ShowActivated         = false;
            Topmost               = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Title                 = "KUID";

            BuildUI();
            SourceInitialized += (_, _) => MakeToolWindow();
            Loaded += (_, _) => PlayIntro();

            // Red de seguridad: pase lo que pase, la pantalla de carga no se queda en pantalla para siempre.
            var watchdog = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromSeconds(25) };
            watchdog.Tick += (_, _) => { watchdog.Stop(); Finish(0); };
            watchdog.Start();
        }

        // ── Construcción ──────────────────────────────────────────────────────
        private void BuildUI()
        {
            var logo = BrandAssets.LoadLogo();

            // Anillo: pista + dos arcos que giran en sentidos opuestos (Canvas de 136 px para que el giro sea sobre el centro).
            var track = new Ellipse
            {
                Width = 136, Height = 136, StrokeThickness = 3,
                Stroke = new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF))
            };
            var arcAHost = MakeArc("M 68,2 A 66,66 0 0 1 125.2,101", 3,
                new LinearGradientBrush(Blue, Violet, 45), _arcA);
            var arcBHost = MakeArc("M 68,134 A 66,66 0 0 1 10.8,101", 2,
                new SolidColorBrush(Color.FromArgb(0x8C, Violet.R, Violet.G, Violet.B)), _arcB);

            // Logo + destello que lo recorre (el destello solo pinta donde hay logo gracias a la máscara de opacidad).
            _logoHost.Width = 92; _logoHost.Height = 92;
            _logoHost.RenderTransformOrigin = new Point(0.5, 0.5);
            _logoHost.RenderTransform = _hostScale;
            _logoHost.Opacity = 0;
            if (logo != null)
            {
                var image = new Image
                {
                    Source = logo, Width = 92, Height = 92,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = _breath
                };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                _logoHost.Children.Add(image);

                var sheen = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.4),
                    RelativeTransform = _shimmer
                };
                sheen.GradientStops.Add(new GradientStop(Colors.Transparent, 0.0));
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF), 0.5));
                sheen.GradientStops.Add(new GradientStop(Colors.Transparent, 1.0));
                _logoHost.Children.Add(new Rectangle
                {
                    Width = 92, Height = 92, Fill = sheen,
                    OpacityMask = new ImageBrush(logo), IsHitTestVisible = false
                });
            }
            else
            {
                _logoHost.Children.Add(new TextBlock
                {
                    Text = "K", FontSize = 56, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Blue),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                });
            }

            var logoArea = new Grid { Width = 140, Height = 140, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 30, 0, 0) };
            logoArea.Children.Add(track);
            logoArea.Children.Add(arcBHost);
            logoArea.Children.Add(arcAHost);
            logoArea.Children.Add(_logoHost);

            // Título «KUID» letra a letra.
            var title = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
            foreach (char c in "KUID")
            {
                var letter = new TextBlock
                {
                    Text = c.ToString(), FontSize = 25, FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White, Margin = new Thickness(3, 0, 3, 0),
                    Opacity = 0, RenderTransform = new TranslateTransform(0, 8)
                };
                _letters.Add(letter);
                title.Children.Add(letter);
            }

            _tagline.Text = "Tu escritorio, organizado con estilo";
            _tagline.FontSize = 11;
            _tagline.Foreground = new SolidColorBrush(Color.FromRgb(0x8F, 0xA3, 0xC7));
            _tagline.HorizontalAlignment = HorizontalAlignment.Center;
            _tagline.Margin = new Thickness(0, 2, 0, 0);
            _tagline.Opacity = 0;

            _status.Text = "Iniciando…";
            _status.FontSize = 11;
            _status.Foreground = new SolidColorBrush(Color.FromRgb(0xB6, 0xC4, 0xDE));
            _status.HorizontalAlignment = HorizontalAlignment.Center;
            _status.Margin = new Thickness(0, 16, 0, 0);

            _barFill.Height = 3;
            _barFill.Width = 0;
            _barFill.HorizontalAlignment = HorizontalAlignment.Left;
            _barFill.CornerRadius = new CornerRadius(2);
            _barFill.Background = new LinearGradientBrush(Blue, Violet, 0);
            var bar = new Border
            {
                Width = BarWidth, Height = 3, CornerRadius = new CornerRadius(2), ClipToBounds = true,
                Background = new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 9, 0, 0),
                Child = _barFill
            };

            var version = new TextBlock
            {
                Text = VersionText(),
                FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromArgb(0x70, 0x8F, 0xA3, 0xC7)),
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0)
            };

            var stack = new StackPanel();
            stack.Children.Add(logoArea);
            stack.Children.Add(title);
            stack.Children.Add(_tagline);
            stack.Children.Add(_status);
            stack.Children.Add(bar);
            stack.Children.Add(version);

            var card = new Border
            {
                CornerRadius = new CornerRadius(20),
                Background = new LinearGradientBrush(Color.FromRgb(0x0E, 0x17, 0x2B), Color.FromRgb(0x08, 0x0D, 0x19), 90),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { Color = Blue, BlurRadius = 38, ShadowDepth = 0, Opacity = 0.35 },
                Child = stack
            };

            var root = new Grid
            {
                Margin = new Thickness(24),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _cardScale
            };
            root.Children.Add(card);
            Content = root;
        }

        /// <summary>«v1.2.3». Se arma a mano: Version.ToString(3) lanza si la versión solo trae 2 componentes.</summary>
        private static string VersionText()
        {
            try
            {
                var v = UpdateService.CurrentVersion;
                return $"v{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
            }
            catch (Exception err)
            {
                Logger.Debug("Pantalla de carga: versión", err);
                return "";
            }
        }

        private static Canvas MakeArc(string data, double thickness, Brush stroke, RotateTransform rotate)
        {
            var path = new Path
            {
                Data = Geometry.Parse(data),
                Stroke = stroke, StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            };
            var host = new Canvas
            {
                Width = 136, Height = 136,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = rotate
            };
            host.Children.Add(path);
            return host;
        }

        // ── Animaciones ───────────────────────────────────────────────────────
        private static Duration Ms(int ms) => new(TimeSpan.FromMilliseconds(ms));

        private void PlayIntro()
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(260)));

            if (!_animate)
            {
                // «Mostrar animaciones» desactivado en Windows: todo aparece ya, sin movimiento.
                _logoHost.Opacity = 1;
                _tagline.Opacity = 1;
                foreach (var l in _letters) { l.Opacity = 1; ((TranslateTransform)l.RenderTransform).Y = 0; }
                return;
            }

            var cubic = new CubicEase { EasingMode = EasingMode.EaseOut };
            var cardIn = new DoubleAnimation(0.94, 1, Ms(380)) { EasingFunction = cubic };
            _cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, cardIn);
            _cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, cardIn);

            var pop = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 };
            var hostIn = new DoubleAnimation(0.6, 1, Ms(520)) { EasingFunction = pop, BeginTime = TimeSpan.FromMilliseconds(120) };
            _hostScale.BeginAnimation(ScaleTransform.ScaleXProperty, hostIn);
            _hostScale.BeginAnimation(ScaleTransform.ScaleYProperty, hostIn);
            _logoHost.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, Ms(300)) { BeginTime = TimeSpan.FromMilliseconds(120) });

            _arcA.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, Ms(1500)) { RepeatBehavior = RepeatBehavior.Forever });
            _arcB.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, -360, Ms(2300)) { RepeatBehavior = RepeatBehavior.Forever });

            _shimmer.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-1.5, 1.5, Ms(2000)) { BeginTime = TimeSpan.FromMilliseconds(650), RepeatBehavior = RepeatBehavior.Forever });

            var breathe = new DoubleAnimation(1.0, 1.035, Ms(1400))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                BeginTime = TimeSpan.FromMilliseconds(900)
            };
            _breath.BeginAnimation(ScaleTransform.ScaleXProperty, breathe);
            _breath.BeginAnimation(ScaleTransform.ScaleYProperty, breathe);

            for (int i = 0; i < _letters.Count; i++)
            {
                var delay = TimeSpan.FromMilliseconds(450 + i * 80);
                _letters[i].BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(280)) { BeginTime = delay });
                ((TranslateTransform)_letters[i].RenderTransform).BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(8, 0, Ms(280)) { BeginTime = delay, EasingFunction = cubic });
            }
            _tagline.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, Ms(400)) { BeginTime = TimeSpan.FromMilliseconds(850) });
        }

        public void SetStatus(string text, double progress)
        {
            if (_finishing && text != "Listo") return;
            progress = Math.Clamp(progress, 0, 1);

            if (_status.Text != text)
            {
                var fadeOut = new DoubleAnimation(0, Ms(70));
                fadeOut.Completed += (_, _) =>
                {
                    _status.Text = text;
                    _status.BeginAnimation(OpacityProperty, new DoubleAnimation(1, Ms(120)));
                };
                _status.BeginAnimation(OpacityProperty, fadeOut);
            }

            _barFill.BeginAnimation(WidthProperty,
                new DoubleAnimation(progress * BarWidth, Ms(350)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }

        public void Finish(int remainingMs)
        {
            if (_finishing) return;
            _finishing = true;
            SetStatus("Listo", 1.0);

            var timer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
            { Interval = TimeSpan.FromMilliseconds(Math.Max(0, remainingMs) + 280) };
            timer.Tick += (_, _) => { timer.Stop(); PlayExit(); };
            timer.Start();
        }

        private void PlayExit()
        {
            var fade = new DoubleAnimation(1, 0, Ms(280)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
            fade.Completed += (_, _) =>
            {
                try { Close(); }
                catch (Exception err) { Logger.Debug("Pantalla de carga: cierre", err); }
            };
            var grow = new DoubleAnimation(1, 1.05, Ms(280));
            _cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            _cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            BeginAnimation(OpacityProperty, fade);
        }

        // ── Ventana de herramientas: sin Alt+Tab ni robo de foco ──────────────
        private const int GWL_EXSTYLE      = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        private void MakeToolWindow()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            }
            catch (Exception err) { Logger.Debug("Pantalla de carga: estilo de ventana", err); }
        }
    }
}
