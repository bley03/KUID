using KUID.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace KUID.Views
{
    /// <summary>
    /// Guía de inicio de KUID: 9 páginas (bienvenida, crear, llenar, controlar, personalizar, Peek, rendimiento, herramientas y cierre),
    /// cada una con una mini animación. Todo lo que cuenta existe en la aplicación (se verificó contra el código).
    /// «Saltar guía» siempre visible (y Esc); se recuerda que ya se vio, así que no vuelve a salir sola al arrancar.
    /// Se reabre desde la bandeja («Guía de inicio») y desde Configuración → Sistema → Ver guía. Construida en código, sin XAML.
    /// </summary>
    public class OnboardingWindow : Window
    {
        // Segoe MDL2 Assets / Segoe Fluent Icons
        private const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets, Segoe UI Symbol";
        private const int PageCount = 9;

        private sealed record Item(string Glyph, string Title, string Text);
        private sealed record GuidePage(string Title, string Subtitle, string Illustration, Item[] Items, string? ActionLabel = null, Action? Action = null);

        private static OnboardingWindow? _current;

        private readonly Color _accent;
        private readonly bool _animations = SystemParameters.ClientAreaAnimation;   // «Mostrar animaciones» de Windows
        private readonly Grid _pageHost = new() { ClipToBounds = true };
        private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        private readonly List<Border> _dotViews = new();
        private readonly List<Action> _cleanup = new();   // detiene las animaciones en bucle de la página que se abandona
        private readonly Border _backButton;
        private readonly Border _nextButton;
        private readonly TextBlock _nextText;
        private int _index = -1;
        private bool _closing;

        /// <summary>Abre la guía (o trae al frente la que ya está abierta). Llamar desde el hilo de la interfaz.</summary>
        public static void ShowGuide()
        {
            if (_current != null) { _current.Activate(); return; }
            _current = new OnboardingWindow();
            _current.Closed += (_, _) => { _current = null; };
            _current.Show();
        }

        public OnboardingWindow()
        {
            _accent = ResolveAccent();

            Width  = 520;
            Height = 670;
            WindowStyle           = WindowStyle.None;
            AllowsTransparency    = true;
            Background            = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode            = ResizeMode.NoResize;
            Topmost               = true;
            Title                 = "KUID — Guía de inicio";

            _backButton = MakeButton("← Atrás", primary: false, out _);
            _nextButton = MakeButton("Siguiente →", primary: true, out _nextText);

            BuildUI();
            PreviewKeyDown += OnPreviewKeyDown;
            Loaded += (_, _) => { PlayEntrance(); GoTo(0, 1); };
            Closed += (_, _) => OnClosedMarkSeen();
        }

        private static Color ResolveAccent()
        {
            if (Application.Current?.TryFindResource("AppAccent") is SolidColorBrush b) return b.Color;
            return Color.FromRgb(0x5B, 0x9C, 0xF6);
        }

        private static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

        private static Color Lighten(Color c, double amount) => Color.FromRgb(
            (byte)(c.R + (255 - c.R) * amount),
            (byte)(c.G + (255 - c.G) * amount),
            (byte)(c.B + (255 - c.B) * amount));

        private static Duration Ms(int ms) => new(TimeSpan.FromMilliseconds(ms));
        private static KeyTime At(double seconds) => KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds));

        // ── Contenido de las páginas (se reconstruye en cada visita: el atajo de Peek puede haber cambiado) ──
        private GuidePage[] BuildPages()
        {
            var s = FenceManager.Instance.Settings;
            var hotkey = PeekHotkey.ResolveOrDefault(s.PeekHotkey);
            string keys = hotkey.Display();

            string peekSubtitle = s.PeekToggle
                ? $"Pulsa {keys} para verlos sobre cualquier ventana y otra vez para ocultarlos."
                : $"Mantén {keys} para verlos sobre cualquier ventana; suéltalo y vuelven al escritorio.";

            var peekItems = new List<Item>
            {
                new("\uE7B3", "Atajo configurable", $"Ahora es {keys}. Cámbialo en Configuración → Peek y Atajos → Cambiar atajo."),
                new("\uE8AB", "Mantener o alternar", "Por defecto se ven mientras mantienes el atajo. Si prefieres pulsar una vez y otra para ocultar, activa el modo alternar."),
                new("\uE7B3", "También con el ratón", "Bandeja → 👁 Mostrar paneles (Peek) los enseña unos segundos."),
            };
            if (!s.PeekEnabled)
                peekItems.Insert(0, new Item("\uE7BA", "Peek está desactivado", "Actívalo en Configuración → Peek y Atajos para usar el atajo."));

            // Botón «Probar Peek ahora»: solo si Peek está activo.
            string? peekLabel = null;
            Action? peekAction = null;
            if (s.PeekEnabled)
            {
                peekLabel  = "Probar Peek ahora";
                peekAction = () => PeekService.Instance.PeekBriefly();
            }

            return new[]
            {
                new GuidePage("Bienvenido a KUID", "Organiza tu escritorio en paneles de accesos directos, con un estilo que es solo tuyo.", "logo", Array.Empty<Item>()),

                new GuidePage("Crea tu primer panel", "Un panel (fence) es una caja de accesos directos que vive en tu escritorio.", "create", new[]
                {
                    new Item("\uE710", "Desde la bandeja del sistema", "Clic derecho en el icono de KUID → ➕ Nuevo Fence. El panel aparece en tu escritorio, listo para moverlo donde quieras."),
                    new Item("\uE8B7", "Portales de carpeta", "Bandeja → 📁 Nuevo Portal de Carpeta…: el panel refleja una carpeta en vivo (Descargas, Documentos…)."),
                    new Item("\uE71D", "Organizar el escritorio", "Bandeja → 🧹 Organizar Escritorio Ahora reparte tus archivos en paneles según reglas (Configuración → Organización)."),
                }),

                new GuidePage("Llena y ordena tus paneles", "Todo se hace arrastrando.", "fill", new[]
                {
                    new Item("\uE8A7", "Arrastra y suelta", "Suelta archivos, carpetas o accesos directos (.lnk) dentro del panel. Puedes soltar muchos a la vez."),
                    new Item("\uE8CB", "Reordena arrastrando", "Mueve un icono dentro del panel: una línea marca dónde caerá."),
                    new Item("\uE712", "Clic derecho en un icono", "Abrir, Abrir ubicación, Renombrar, Recargar ícono o Eliminar. Al pasar el ratón también aparece una ✕ para quitarlo."),
                }),

                new GuidePage("Controla cada panel", "La barra de título tiene todo lo que necesitas.", "control", new[]
                {
                    new Item("\uE70F", "Renombrar", "Doble clic sobre el título del panel."),
                    new Item("\uE72E", "Bloquear, anclar y colapsar", "🔓/🔒 bloquea el movimiento · 📌 ancla el panel expandido · − / + lo colapsa o expande."),
                    new Item("\uE713", "Tres modos", "Estático, Auto-Roll (se pliega solo y se abre al acercar el ratón) o Siempre colapsado: se elige en la tuerca ⚙."),
                    new Item("\uE8B9", "Clic derecho en la barra", "Recargar contenido, Skin de imagen (PNG), Vincular a carpeta y más."),
                }),

                new GuidePage("Hazlo tuyo", "Abre la Configuración con la tuerca ⚙ de un panel o con doble clic en el icono de la bandeja. En Inicio eliges una tarea y Ctrl + K busca cualquier ajuste.", "custom", new[]
                {
                    new Item("\uE790", "Tema y Colores", "Fondo, bordes, tintes y temas animados con partículas (lluvia, luciérnagas, meteoros…)."),
                    new Item("\uE8FD", "Iconos, marco y título", "Iconos: tamaño, nombres y animaciones al pasar el ratón y al abrir. Marco y Título: bordes, esquinas, barra de título y skins de imagen."),
                    new Item("\uE713", "Comportamiento", "Modo de los paneles, imán entre paneles y visibilidad en reposo (Fantasma o barra limpia)."),
                    new Item("\uE8FB", "Aplicar a Todos", "Propaga un estilo a todos tus paneles de una vez."),
                }, "Abrir Configuración", () => FenceManager.Instance.OpenGlobalSettings()),

                new GuidePage("Peek: tus paneles al instante", peekSubtitle, "peek", peekItems.ToArray(), peekLabel, peekAction),

                new GuidePage("Rinde bien, también al jugar", "KUID cuida tu GPU y tu batería.", "perf", new[]
                {
                    new Item("\uE7FC", "Gaming automático", "Con un juego a pantalla completa delante, KUID baja su consumo solo y vuelve a la normalidad al salir."),
                    new Item("\uE713", "Tres perfiles", "Equilibrado, Gaming o Ahorro de recursos: se cambian desde la bandeja → 🎮 Rendimiento."),
                    new Item("\uE768", "Animaciones a tu medida", "Elige la fluidez (automática o 30 fps) y, si quieres, pausa las animaciones cuando no usas el panel (Configuración → Rendimiento)."),
                    new Item("\uE890", "Pantallas OLED", "El modo Fantasma al 0 % oculta del todo el panel en reposo y pausa sus animaciones."),
                }),

                new GuidePage("Más herramientas", "El resto está en el menú de la bandeja.", "tools", new[]
                {
                    new Item("\uE721", "Buscar", "🔍 Buscar Acceso Directo busca en todos tus paneles por nombre o ruta."),
                    new Item("\uE7A7", "Restaurar un panel", "↩ Recupera el último panel que eliminaste."),
                    new Item("\uE898", "Exportar e importar", "📤 / 📥 Guarda o carga tu layout. Las copias de seguridad están en Configuración → Datos y Copias."),
                    new Item("\uE8B9", "Decoración", "Coloca imágenes y GIF sueltos en el escritorio: Configuración → Marco y Título → Skin de imagen → 🎨 Galería de decoración."),
                    new Item("\uE72C", "Actualizaciones", "🔄 Buscar Actualizaciones; KUID también avisa cuando hay una versión nueva."),
                }),

                new GuidePage("Todo listo", "Ya conoces lo esencial.", "done", Array.Empty<Item>()),
            };
        }

        // ── Construcción ──────────────────────────────────────────────────────
        private void BuildUI()
        {
            var root = new Border
            {
                Background      = new LinearGradientBrush(Color.FromRgb(0x0E, 0x17, 0x2B), Color.FromRgb(0x08, 0x0D, 0x19), 90),
                CornerRadius    = new CornerRadius(18),
                BorderBrush     = Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Margin          = new Thickness(20),
                Effect          = new DropShadowEffect { Color = Colors.Black, BlurRadius = 36, ShadowDepth = 0, Opacity = 0.6 }
            };

            // Arrastrar la ventana desde zonas libres (no desde botones).
            root.MouseLeftButtonDown += (_, e) =>
            {
                if (e.OriginalSource is FrameworkElement fe && fe.Cursor == Cursors.Hand) return;
                if (e.LeftButton == MouseButtonState.Pressed)
                    try { DragMove(); } catch (Exception err) { Logger.Debug("DragMove interrumpido (ratón soltado)", err); }
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Barra superior: logo + nombre · «Saltar guía»
            var top = new Grid { Margin = new Thickness(22, 18, 18, 0) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var brand = new StackPanel { Orientation = Orientation.Horizontal };
            var logo = BrandAssets.LoadLogo();
            if (logo != null)
            {
                var img = new Image { Source = logo, Width = 24, Height = 24, Margin = new Thickness(0, 0, 8, 0) };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                brand.Children.Add(img);
            }
            brand.Children.Add(new TextBlock
            {
                Text = "KUID", Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            top.Children.Add(brand);

            var skipLabel = new TextBlock
            {
                Text = "Saltar guía", FontSize = 11.5, FontWeight = FontWeights.SemiBold,
                Foreground = Frozen(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var skip = new Border
            {
                CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 6, 14, 6), Cursor = Cursors.Hand,
                Background = Frozen(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
                BorderBrush = Frozen(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
                ToolTip = "Cerrar la guía (Esc). Puedes volver a verla desde la bandeja.",
                Child = skipLabel
            };
            skip.MouseEnter += (_, _) => skip.Background = Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
            skip.MouseLeave += (_, _) => skip.Background = Frozen(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
            skip.MouseLeftButtonDown += (_, e) => e.Handled = true;
            skip.MouseLeftButtonUp   += (_, e) => { e.Handled = true; CloseAnimated(); };
            Grid.SetColumn(skip, 1);
            top.Children.Add(skip);
            Grid.SetRow(top, 0);
            grid.Children.Add(top);

            Grid.SetRow(_pageHost, 1);
            grid.Children.Add(_pageHost);

            // Pie: puntos (clicables) · Atrás / Siguiente
            for (int i = 0; i < PageCount; i++)
            {
                int target = i;
                var dot = new Border
                {
                    Width = 7, Height = 7, CornerRadius = new CornerRadius(4),
                    Background = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF))
                };
                _dotViews.Add(dot);
                var hit = new Border
                {
                    Background = Brushes.Transparent, Padding = new Thickness(2, 8, 2, 8), Cursor = Cursors.Hand,
                    ToolTip = $"Ir a la página {i + 1}", Child = dot
                };
                hit.MouseLeftButtonDown += (_, e) => e.Handled = true;
                hit.MouseLeftButtonUp   += (_, e) => { e.Handled = true; if (target != _index) GoTo(target, target > _index ? 1 : -1); };
                _dots.Children.Add(hit);
            }

            var footer = new Grid { Margin = new Thickness(26, 10, 26, 24) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _backButton.Margin = new Thickness(0, 0, 8, 0);
            _backButton.MouseLeftButtonUp += (_, e) => { e.Handled = true; Step(-1); };
            _nextButton.MouseLeftButtonUp += (_, e) => { e.Handled = true; OnNext(); };

            Grid.SetColumn(_dots, 0);        footer.Children.Add(_dots);
            Grid.SetColumn(_backButton, 1);  footer.Children.Add(_backButton);
            Grid.SetColumn(_nextButton, 2);  footer.Children.Add(_nextButton);
            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);

            root.Child = grid;
            Content = root;
        }

        private Border MakeButton(string text, bool primary, out TextBlock label)
        {
            label = new TextBlock
            {
                Text = text, FontSize = 12.5, FontWeight = FontWeights.SemiBold,
                Foreground = primary ? Brushes.White : Frozen(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };

            Brush Normal() => primary ? Frozen(_accent) : Frozen(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
            Brush Hover()  => primary ? Frozen(Lighten(_accent, 0.18)) : Frozen(Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF));

            var button = new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 9, 18, 9),
                MinWidth = primary ? 140 : 0, Cursor = Cursors.Hand, Background = Normal(), Child = label
            };
            button.MouseEnter += (_, _) => button.Background = Hover();
            button.MouseLeave += (_, _) => button.Background = Normal();
            button.MouseLeftButtonDown += (_, e) => e.Handled = true;   // que el clic no llegue al arrastre de la ventana
            return button;
        }

        // ── Navegación ────────────────────────────────────────────────────────
        private bool HasPanels => FenceManager.Instance.Fences.Any();

        private void Step(int delta)
        {
            int target = Math.Clamp(_index + delta, 0, PageCount - 1);
            if (target != _index) GoTo(target, delta >= 0 ? 1 : -1);
        }

        private void OnNext()
        {
            if (_index < PageCount - 1) { Step(1); return; }

            // Última página: crear el primer panel (solo si aún no hay ninguno) y cerrar.
            if (!HasPanels) FenceManager.Instance.CreateDefaultFence();
            CloseAnimated();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Right:
                case Key.Enter:
                case Key.Space: OnNext(); e.Handled = true; break;
                case Key.Left:  Step(-1); e.Handled = true; break;
                case Key.Escape: CloseAnimated(); e.Handled = true; break;
            }
        }

        private void GoTo(int index, int direction)
        {
            foreach (var stop in _cleanup) { try { stop(); } catch (Exception err) { Logger.Debug("Guía: detener animación", err); } }
            _cleanup.Clear();

            _index = index;
            var page = BuildPages()[index];
            bool last = index == PageCount - 1;

            _backButton.Visibility = index == 0 ? Visibility.Hidden : Visibility.Visible;
            _nextText.Text = last ? (HasPanels ? "¡Listo!" : "Crear mi primer panel") : (index == 0 ? "Empezar →" : "Siguiente →");
            UpdateDots();

            var content = BuildPage(index, page, last);
            _pageHost.Children.Clear();
            _pageHost.Children.Add(content);

            if (!_animations) return;

            var slide = new TranslateTransform(28 * direction, 0);
            content.RenderTransform = slide;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(28 * direction, 0, Ms(260)) { EasingFunction = ease });
            content.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(220)));

            // Las filas entran escalonadas.
            if (content is Panel panel)
            {
                int n = 0;
                foreach (FrameworkElement row in panel.Children.OfType<FrameworkElement>().Where(c => c.Tag as string == "row"))
                {
                    var t = new TranslateTransform(0, 10);
                    row.RenderTransform = t;
                    row.Opacity = 0;
                    var delay = TimeSpan.FromMilliseconds(120 + n * 70);
                    row.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(260)) { BeginTime = delay });
                    t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, Ms(260)) { BeginTime = delay, EasingFunction = ease });
                    n++;
                }
            }
        }

        private void UpdateDots()
        {
            for (int i = 0; i < _dotViews.Count; i++)
            {
                var dot = _dotViews[i];
                bool active = i == _index;
                dot.Background = Frozen(active ? _accent : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
                dot.BeginAnimation(WidthProperty, new DoubleAnimation(active ? 22 : 7, Ms(220))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        // ── Páginas ───────────────────────────────────────────────────────────
        private FrameworkElement BuildPage(int index, GuidePage page, bool last)
        {
            var stack = new StackPanel { Margin = new Thickness(36, 4, 36, 0), VerticalAlignment = VerticalAlignment.Top };
            bool hero = page.Items.Length == 0;

            var illu = BuildIllustration(page.Illustration);
            illu.HorizontalAlignment = HorizontalAlignment.Center;
            illu.Margin = new Thickness(0, hero ? 22 : 8, 0, 0);
            stack.Children.Add(illu);

            stack.Children.Add(new TextBlock
            {
                Text = page.Title, FontSize = hero ? 26 : 21, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                HorizontalAlignment = hero ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                Margin = new Thickness(0, hero ? 20 : 14, 0, 0)
            });
            stack.Children.Add(new TextBlock
            {
                Text = page.Subtitle, FontSize = 12.5, TextWrapping = TextWrapping.Wrap,
                Foreground = Frozen(Color.FromRgb(0x9F, 0xB0, 0xCC)),
                HorizontalAlignment = hero ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                TextAlignment = hero ? TextAlignment.Center : TextAlignment.Left,
                Margin = new Thickness(0, 6, 0, hero ? 0 : 18)
            });

            foreach (var item in page.Items)
                stack.Children.Add(MakeRow(item));

            if (page.ActionLabel != null && page.Action != null)
                stack.Children.Add(MakeAction(page.ActionLabel, page.Action));

            if (index == 0)
            {
                stack.Children.Add(MakeChips(new[] { "Paneles a tu medida", "Temas animados", "Poco consumo" }));
                stack.Children.Add(new TextBlock
                {
                    Text = "Te enseñamos lo esencial en menos de un minuto. Puedes saltar la guía cuando quieras.",
                    FontSize = 11.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                    Foreground = Frozen(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)),
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0)
                });
            }

            if (last)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "Puedes volver a ver esta guía cuando quieras: bandeja del sistema → 📖 Guía de inicio, o Configuración → Sistema → Ver guía.",
                    FontSize = 11.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                    Foreground = Frozen(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 20, 8, 0)
                });

                var explore = new TextBlock
                {
                    Text = "Explorar por mi cuenta", FontSize = 11.5, Cursor = Cursors.Hand,
                    Foreground = Frozen(_accent), HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 16, 0, 0), Padding = new Thickness(8, 4, 8, 4)
                };
                explore.MouseLeftButtonDown += (_, e) => e.Handled = true;
                explore.MouseLeftButtonUp   += (_, e) => { e.Handled = true; CloseAnimated(); };
                stack.Children.Add(explore);
            }

            return stack;
        }

        private FrameworkElement MakeRow(Item item)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 14), Tag = "row" };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            row.Children.Add(new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(11),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Background  = Frozen(WithAlpha(_accent, 0x24)),
                BorderBrush = Frozen(WithAlpha(_accent, 0x55)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = item.Glyph, FontFamily = new FontFamily(IconFont), FontSize = 17, Foreground = Frozen(_accent),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            });

            var text = new StackPanel { Margin = new Thickness(2, 1, 0, 0) };
            text.Children.Add(new TextBlock { Text = item.Title, Foreground = Brushes.White, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            text.Children.Add(new TextBlock
            {
                Text = item.Text, TextWrapping = TextWrapping.Wrap, FontSize = 11.5,
                Foreground = Frozen(Color.FromRgb(0xA9, 0xB6, 0xCE)), Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            return row;
        }

        private FrameworkElement MakeAction(string label, Action action)
        {
            var text = new TextBlock
            {
                Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Frozen(_accent),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var button = new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 8, 16, 8), Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(50, 2, 0, 0),
                Background = Frozen(WithAlpha(_accent, 0x1E)),
                BorderBrush = Frozen(WithAlpha(_accent, 0x66)), BorderThickness = new Thickness(1),
                Child = text
            };
            button.MouseEnter += (_, _) => button.Background = Frozen(WithAlpha(_accent, 0x38));
            button.MouseLeave += (_, _) => button.Background = Frozen(WithAlpha(_accent, 0x1E));
            button.MouseLeftButtonDown += (_, e) => e.Handled = true;
            button.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                try { action(); }
                catch (Exception err) { Logger.Warn("Guía: la acción de la página falló", err); }
            };
            return button;
        }

        private FrameworkElement MakeChips(string[] labels)
        {
            var panel = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 22, 0, 0) };
            foreach (var label in labels)
            {
                panel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(4),
                    Background = Frozen(WithAlpha(_accent, 0x1E)), BorderBrush = Frozen(WithAlpha(_accent, 0x55)), BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = label, FontSize = 11.5, Foreground = Frozen(Lighten(_accent, 0.35)) }
                });
            }
            return panel;
        }

        // ── Ilustraciones (mini animaciones de cada página) ──────────────────
        private FrameworkElement BuildIllustration(string kind)
        {
            try
            {
                FrameworkElement result = kind switch
                {
                    "logo"    => MakeHeroLogo(104),
                    "done"    => MakeHeroLogo(78),
                    "create"  => IlluCreate(),
                    "fill"    => IlluFill(),
                    "control" => IlluControl(),
                    "custom"  => IlluCustom(),
                    "peek"    => IlluPeek(),
                    "perf"    => IlluPerf(),
                    "tools"   => IlluTools(),
                    _         => new Grid()
                };
                return result;
            }
            catch (Exception err)
            {
                Logger.Debug("Guía: no se pudo dibujar la ilustración", err);
                return new Grid();
            }
        }

        /// <summary>Animación en bucle que se detiene al cambiar de página.</summary>
        private void Loop(IAnimatable target, DependencyProperty property, AnimationTimeline animation)
        {
            if (!_animations) return;
            animation.RepeatBehavior = RepeatBehavior.Forever;
            target.BeginAnimation(property, animation);
            _cleanup.Add(() => target.BeginAnimation(property, null));
        }

        private void PopIn(UIElement element, int delayMs)
        {
            var scale = new ScaleTransform(_animations ? 0 : 1, _animations ? 0 : 1);
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = scale;
            if (!_animations) return;

            var pop = new DoubleAnimation(0, 1, Ms(380))
            {
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 }
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }

        private Border Tile(double size, Color color) => new()
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(6),
            Background = Frozen(color), Margin = new Thickness(4)
        };

        private Border PanelMock(double width, double height, Panel body, Brush? borderBrush = null, string title = "Mis Accesos")
        {
            var titleBar = new Border
            {
                Height = 18, CornerRadius = new CornerRadius(9, 9, 0, 0),
                Background = Frozen(WithAlpha(_accent, 0x30)),
                Child = new TextBlock
                {
                    Text = title, FontSize = 9, Foreground = Frozen(Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF)),
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0)
                }
            };
            var content = new StackPanel();
            content.Children.Add(titleBar);
            content.Children.Add(body);
            return new Border
            {
                Width = width, Height = height, CornerRadius = new CornerRadius(10),
                Background = Frozen(Color.FromRgb(0x10, 0x1A, 0x30)),
                BorderBrush = borderBrush ?? Frozen(WithAlpha(_accent, 0x70)), BorderThickness = new Thickness(1.5),
                Child = content
            };
        }

        private StackPanel TileRow(int count, out List<Border> tiles)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 8, 6, 0) };
            tiles = new List<Border>();
            Color[] palette =
            {
                WithAlpha(_accent, 0xFF), Color.FromRgb(0xA7, 0x8B, 0xFA), Color.FromRgb(0x34, 0xD3, 0x99),
                Color.FromRgb(0xF4, 0x72, 0xB6), Color.FromRgb(0xFB, 0xBF, 0x24)
            };
            for (int i = 0; i < count; i++)
            {
                var tile = Tile(22, palette[i % palette.Length]);
                tiles.Add(tile);
                row.Children.Add(tile);
            }
            return row;
        }

        private TextBlock Glyph(string glyph, double size, Brush brush) => new()
        {
            Text = glyph, FontFamily = new FontFamily(IconFont), FontSize = size, Foreground = brush,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };

        private static TextBlock Caption(string text) => new()
        {
            Text = text, FontSize = 10.5, Foreground = Frozen(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0)
        };

        private FrameworkElement MakeHeroLogo(double size)
        {
            var host = new Grid { Width = size + 36, Height = size + 36, HorizontalAlignment = HorizontalAlignment.Center };

            // Halo suave con el acento detrás del logo.
            host.Children.Add(new Ellipse
            {
                Width = size + 30, Height = size + 30,
                Fill = new RadialGradientBrush(WithAlpha(_accent, 0x55), Colors.Transparent)
            });

            var logo = BrandAssets.LoadLogo();
            FrameworkElement mark;
            if (logo != null)
            {
                var img = new Image { Source = logo, Width = size, Height = size };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                mark = img;
            }
            else
            {
                mark = Glyph("K", size * 0.6, Frozen(_accent));
            }

            var breath = new ScaleTransform(1, 1);
            mark.RenderTransformOrigin = new Point(0.5, 0.5);
            mark.RenderTransform = breath;
            var swell = new DoubleAnimation(1.0, 1.04, Ms(1500)) { AutoReverse = true, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Loop(breath, ScaleTransform.ScaleXProperty, swell);
            Loop(breath, ScaleTransform.ScaleYProperty, (AnimationTimeline)swell.Clone());

            host.Children.Add(mark);
            return host;
        }

        private FrameworkElement IlluCreate()
        {
            // Icono de la bandeja → panel nuevo con sus accesos apareciendo
            var tray = new Border
            {
                Width = 124, Height = 32, CornerRadius = new CornerRadius(16),
                Background = Frozen(Color.FromRgb(0x17, 0x23, 0x3D)),
                BorderBrush = Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1)
            };
            var trayRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var logo = BrandAssets.LoadLogo();
            if (logo != null)
                trayRow.Children.Add(new Image { Source = logo, Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) });
            trayRow.Children.Add(new TextBlock { Text = "12:00", FontSize = 10.5, Foreground = Frozen(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF)), VerticalAlignment = VerticalAlignment.Center });
            tray.Child = trayRow;

            var row = TileRow(4, out var tiles);
            var panel = PanelMock(176, 78, row);
            for (int i = 0; i < tiles.Count; i++) PopIn(tiles[i], 450 + i * 130);

            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(tray);
            line.Children.Add(new Border { Width = 34, Child = Glyph("\uE72A", 16, Frozen(_accent)) });
            line.Children.Add(panel);

            var box = new StackPanel();
            box.Children.Add(line);
            box.Children.Add(Caption("Bandeja → ➕ Nuevo Fence"));
            return box;
        }

        private FrameworkElement IlluFill()
        {
            // Un icono entra en el panel y una línea marca dónde caerá
            var row = TileRow(3, out _);
            var panel = PanelMock(200, 78, row);
            panel.HorizontalAlignment = HorizontalAlignment.Center;

            var insertion = new Border
            {
                Width = 2.5, Height = 26, CornerRadius = new CornerRadius(1.5), Background = Frozen(_accent),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(145, 31, 0, 0), Opacity = 0
            };
            var travel = new TranslateTransform(0, 0);
            var dragged = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Background = Frozen(Color.FromRgb(0xF4, 0x72, 0xB6)),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(10, 74, 0, 0), RenderTransform = travel, Opacity = 0,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 8, ShadowDepth = 2, Opacity = 0.5 }
            };

            var x = new DoubleAnimationUsingKeyFrames { Duration = Ms(3200) };
            x.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(0)));
            x.KeyFrames.Add(new EasingDoubleKeyFrame(139, At(1.5), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            x.KeyFrames.Add(new LinearDoubleKeyFrame(139, At(2.4)));
            x.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(3.2)));
            var y = new DoubleAnimationUsingKeyFrames { Duration = Ms(3200) };
            y.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(0)));
            y.KeyFrames.Add(new EasingDoubleKeyFrame(-46, At(1.5), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            y.KeyFrames.Add(new LinearDoubleKeyFrame(-46, At(2.4)));
            y.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(3.2)));
            var fade = new DoubleAnimationUsingKeyFrames { Duration = Ms(3200) };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(0)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(0.3)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(2.2)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(2.7)));
            var lineFade = new DoubleAnimationUsingKeyFrames { Duration = Ms(3200) };
            lineFade.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(0)));
            lineFade.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(1.0)));
            lineFade.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(1.3)));
            lineFade.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(2.2)));
            lineFade.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(2.5)));
            Loop(travel, TranslateTransform.XProperty, x);
            Loop(travel, TranslateTransform.YProperty, y);
            Loop(dragged, OpacityProperty, fade);
            Loop(insertion, OpacityProperty, lineFade);

            var stage = new Grid { Width = 300, Height = 100 };
            stage.Children.Add(panel);
            stage.Children.Add(insertion);
            stage.Children.Add(dragged);
            if (!_animations) { dragged.Opacity = 0; insertion.Opacity = 0; }

            var box = new StackPanel();
            box.Children.Add(stage);
            box.Children.Add(Caption("Arrastra archivos, carpetas o accesos directos al panel"));
            return box;
        }

        private FrameworkElement IlluControl()
        {
            // Barra de título con sus cinco botones; un resalte los recorre
            string[] glyphs = { "\uE8B7", "\uE72E", "\uE718", "\uE738", "\uE713" };   // carpeta, bloquear, anclar, colapsar, ajustes

            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var g in glyphs)
                buttons.Children.Add(new Border { Width = 34, Height = 34, Child = Glyph(g, 14, Frozen(Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF))) });

            var shift = new TranslateTransform(0, 0);
            var highlight = new Border
            {
                Width = 30, Height = 28, CornerRadius = new CornerRadius(8), Background = Frozen(WithAlpha(_accent, 0x55)),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0), RenderTransform = shift
            };
            var step = new DoubleAnimationUsingKeyFrames { Duration = Ms(4000) };
            for (int i = 0; i < glyphs.Length; i++)
                step.KeyFrames.Add(new DiscreteDoubleKeyFrame(i * 34, At(i * 0.8)));
            Loop(shift, TranslateTransform.XProperty, step);

            var buttonHost = new Grid { HorizontalAlignment = HorizontalAlignment.Right };
            buttonHost.Children.Add(highlight);
            buttonHost.Children.Add(buttons);

            var bar = new Grid { Width = 300, Height = 40 };
            bar.Children.Add(new TextBlock
            {
                Text = "Mis Accesos", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0)
            });
            bar.Children.Add(buttonHost);

            var frame = new Border
            {
                CornerRadius = new CornerRadius(10), Background = Frozen(WithAlpha(_accent, 0x30)),
                BorderBrush = Frozen(WithAlpha(_accent, 0x70)), BorderThickness = new Thickness(1.5), Child = bar
            };

            var box = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
            box.Children.Add(frame);
            box.Children.Add(Caption("Carpeta · bloquear · anclar · colapsar · ajustes"));
            return box;
        }

        private FrameworkElement IlluCustom()
        {
            // Un panel cambia el color de su borde mientras recorre la paleta
            Color[] palette =
            {
                _accent, Color.FromRgb(0xA7, 0x8B, 0xFA), Color.FromRgb(0x34, 0xD3, 0x99),
                Color.FromRgb(0xF4, 0x72, 0xB6), Color.FromRgb(0xFB, 0xBF, 0x24)
            };

            var swatches = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var c in palette)
                swatches.Children.Add(new Ellipse { Width = 18, Height = 18, Margin = new Thickness(5, 0, 5, 0), Fill = Frozen(c) });

            var border = new SolidColorBrush(palette[0]);
            var anim = new ColorAnimationUsingKeyFrames { Duration = Ms(5000) };
            for (int i = 0; i <= palette.Length; i++)
                anim.KeyFrames.Add(new LinearColorKeyFrame(palette[i % palette.Length], At(i)));
            Loop(border, SolidColorBrush.ColorProperty, anim);

            var row = TileRow(4, out _);
            var panel = PanelMock(176, 78, row, border);
            panel.HorizontalAlignment = HorizontalAlignment.Center;

            var box = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            box.Children.Add(panel);
            box.Children.Add(new Border { Height = 12 });
            box.Children.Add(swatches);
            return box;
        }

        private FrameworkElement IlluPeek()
        {
            // Teclas del atajo que se «pulsan» y, a la vez, los paneles aparecen
            var hotkey = PeekHotkey.ResolveOrDefault(FenceManager.Instance.Settings.PeekHotkey);
            var keys = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var press = new DoubleAnimationUsingKeyFrames { Duration = Ms(3200) };
            press.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(0.4)));
            press.KeyFrames.Add(new LinearDoubleKeyFrame(3, At(0.65)));
            press.KeyFrames.Add(new LinearDoubleKeyFrame(3, At(1.9)));
            press.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(2.15)));
            press.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(3.2)));

            var parts = hotkey.DisplayParts();
            for (int i = 0; i < parts.Count; i++)
            {
                if (i > 0)
                    keys.Children.Add(new TextBlock { Text = "+", FontSize = 13, Foreground = Frozen(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });

                var drop = new TranslateTransform(0, 0);
                var cap = new Border
                {
                    MinWidth = 44, Height = 40, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 0, 10, 0),
                    Background = new LinearGradientBrush(Color.FromRgb(0x2A, 0x3A, 0x5C), Color.FromRgb(0x1B, 0x27, 0x44), 90),
                    BorderBrush = Frozen(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1, 1, 1, 3),
                    RenderTransform = drop,
                    Child = new TextBlock
                    {
                        Text = parts[i], FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Loop(drop, TranslateTransform.YProperty, (AnimationTimeline)press.Clone());
                keys.Children.Add(cap);
            }

            var tiles = TileRow(3, out _);
            var panel = PanelMock(112, 70, tiles);
            var show = new DoubleAnimationUsingKeyFrames { Duration = Ms(3200) };
            show.KeyFrames.Add(new LinearDoubleKeyFrame(0.12, At(0.4)));
            show.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(0.7)));
            show.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(1.9)));
            show.KeyFrames.Add(new LinearDoubleKeyFrame(0.12, At(2.3)));
            show.KeyFrames.Add(new LinearDoubleKeyFrame(0.12, At(3.2)));
            panel.Opacity = 0.12;
            Loop(panel, OpacityProperty, show);

            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            line.Children.Add(keys);
            line.Children.Add(new Border { Width = 30, Child = Glyph("\uE72A", 15, Frozen(_accent)) });
            line.Children.Add(panel);

            var box = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            box.Children.Add(line);
            return box;
        }

        private FrameworkElement IlluPerf()
        {
            // Los tres perfiles se iluminan por turnos
            string[] names = { "Equilibrado", "Gaming", "Ahorro" };
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 26, 0, 0) };

            for (int i = 0; i < names.Length; i++)
            {
                var active = new Border { CornerRadius = new CornerRadius(15), Background = Frozen(WithAlpha(_accent, 0x66)), Opacity = 0 };
                var chip = new Grid { Margin = new Thickness(5, 0, 5, 0) };
                chip.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(15), Background = Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                    BorderBrush = Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1)
                });
                chip.Children.Add(active);
                chip.Children.Add(new TextBlock
                {
                    Text = names[i], FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                    Margin = new Thickness(16, 7, 16, 7), HorizontalAlignment = HorizontalAlignment.Center
                });
                row.Children.Add(chip);

                var cycle = new DoubleAnimationUsingKeyFrames { Duration = Ms(3600) };
                cycle.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, At(0)));
                cycle.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, At(i * 1.2)));
                cycle.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, At((i + 1) * 1.2)));
                Loop(active, OpacityProperty, cycle);
                if (!_animations && i == 0) active.Opacity = 1;
            }

            var box = new StackPanel();
            box.Children.Add(row);
            box.Children.Add(Caption("Bandeja → 🎮 Rendimiento"));
            return box;
        }

        private FrameworkElement IlluTools()
        {
            (string Glyph, string Label)[] tools =
            {
                ("\uE721", "Buscar"), ("\uE7A7", "Restaurar"), ("\uE898", "Exportar"), ("\uE8B9", "Decoración"), ("\uE72C", "Actualizar")
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
            for (int i = 0; i < tools.Length; i++)
            {
                var tile = new StackPanel { Margin = new Thickness(7, 0, 7, 0) };
                tile.Children.Add(new Border
                {
                    Width = 46, Height = 46, CornerRadius = new CornerRadius(13),
                    Background = Frozen(WithAlpha(_accent, 0x24)), BorderBrush = Frozen(WithAlpha(_accent, 0x55)), BorderThickness = new Thickness(1),
                    Child = Glyph(tools[i].Glyph, 19, Frozen(_accent))
                });
                tile.Children.Add(new TextBlock
                {
                    Text = tools[i].Label, FontSize = 9.5, Foreground = Frozen(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF)),
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0)
                });
                PopIn(tile, 150 + i * 110);
                row.Children.Add(tile);
            }
            return row;
        }

        // ── Animaciones de ventana y cierre ───────────────────────────────────
        private void PlayEntrance()
        {
            if (!_animations) return;
            double top = Top;
            Opacity = 0;
            Top = top + 20;
            var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(380)) { EasingFunction = ease });
            BeginAnimation(TopProperty, new DoubleAnimation(top + 20, top, Ms(380)) { EasingFunction = ease });
        }

        private void CloseAnimated()
        {
            if (_closing) return;
            _closing = true;
            if (!_animations) { Close(); return; }

            var fade = new DoubleAnimation(1, 0, Ms(220)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
            fade.Completed += (_, _) => Close();
            BeginAnimation(OpacityProperty, fade);
        }

        /// <summary>Se cierre como se cierre (Saltar, Esc, Empezar, Alt+F4…) la guía queda como vista: no vuelve a salir sola.
        /// Si se salta sin ningún panel, un aviso de la bandeja recuerda el primer paso.</summary>
        private static void OnClosedMarkSeen()
        {
            try
            {
                var manager = FenceManager.Instance;
                if (!manager.Settings.OnboardingSeen)
                {
                    manager.Settings.OnboardingSeen = true;
                    manager.SaveSettings();
                }
                if (!manager.Fences.Any()) manager.ShowFirstPanelHint();
            }
            catch (Exception err) { Logger.Warn("Guía: no se pudo registrar que ya se vio", err); }
        }
    }
}
