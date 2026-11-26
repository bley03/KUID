using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace KUID.Services
{
    /// <summary>
    /// Detecta todo lo que altera el escritorio bajo los paneles y lo reúne en UN solo aviso,
    /// ya con debounce (los sistemas disparan ráfagas de eventos al reconfigurar pantallas):
    ///   • Reinicio de Explorer.exe        (mensaje "TaskbarCreated")
    ///   • Cambio de pantalla/resolución   (WM_DISPLAYCHANGE y SystemEvents.DisplaySettingsChanged)
    ///   • Cambio del área de trabajo      (WM_SETTINGCHANGE / SPI_SETWORKAREA: barra de tareas movida u ocultable)
    ///   • Reanudación tras suspensión     (PowerModes.Resume)
    ///   • Desbloqueo / inicio / reconexión de sesión (SessionSwitch)
    ///
    /// Se inicia una vez (idempotente) y se detiene liberando todo: ventana oculta, temporizador y
    /// suscripciones a eventos estáticos (que de otro modo mantendrían vivo este objeto).
    /// <see cref="EnvironmentChanged"/> siempre se dispara en el hilo de interfaz.
    /// </summary>
    public sealed class DesktopEnvironmentWatcher : IDisposable
    {
        private static readonly Lazy<DesktopEnvironmentWatcher> _instance = new(() => new DesktopEnvironmentWatcher());
        public static DesktopEnvironmentWatcher Instance => _instance.Value;
        private DesktopEnvironmentWatcher() { }

        /// <summary>Texto con los motivos acumulados (para el registro).</summary>
        public event Action<string>? EnvironmentChanged;

        // Esperas antes de reaccionar: tras reanudar o reiniciar Explorer el sistema tarda en estabilizarse.
        private const int DelayDisplayMs  = 800;
        private const int DelayWorkAreaMs = 500;
        private const int DelayExplorerMs = 1500;
        private const int DelaySessionMs  = 1500;
        private const int DelayResumeMs   = 2500;
        private static readonly TimeSpan SettlingWindow = TimeSpan.FromSeconds(4);

        private const int WM_SETTINGCHANGE  = 0x001A;
        private const int WM_DISPLAYCHANGE  = 0x007E;
        private const int SPI_SETWORKAREA   = 0x002F;
        private const int WS_POPUP          = unchecked((int)0x80000000);
        private const int WS_EX_TOOLWINDOW  = 0x00000080;

        private readonly HashSet<string> _pending = new();
        private HwndSource? _source;
        private DispatcherTimer? _timer;
        private Dispatcher? _dispatcher;
        private uint _taskbarCreatedMessage;
        private int _currentDelayMs;
        private bool _started;

        public void Start()
        {
            if (_started) return;   // idempotente: nunca suscripciones duplicadas
            _started = true;

            _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            _taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

            // Ventana oculta de nivel superior: los mensajes broadcast (TaskbarCreated) no llegan
            // a las ventanas "message-only", por eso no se usa HWND_MESSAGE.
            var parameters = new HwndSourceParameters("KuidEnvironmentWatcher")
            {
                WindowStyle         = WS_POPUP,        // sin WS_VISIBLE: nunca se muestra
                ExtendedWindowStyle = WS_EX_TOOLWINDOW, // fuera de la barra de tareas y de Alt+Tab
                PositionX = 0, PositionY = 0, Width = 0, Height = 0
            };
            _source = new HwndSource(parameters);
            _source.AddHook(WndProc);

            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Tick += OnTimerTick;

            SystemEvents.PowerModeChanged       += OnPowerModeChanged;
            SystemEvents.SessionSwitch          += OnSessionSwitch;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            Logger.Info("Vigilante del entorno del escritorio iniciado.");
        }

        public void Stop()
        {
            if (!_started) return;
            _started = false;

            SystemEvents.PowerModeChanged       -= OnPowerModeChanged;
            SystemEvents.SessionSwitch          -= OnSessionSwitch;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

            if (_timer != null)
            {
                _timer.Stop();
                _timer.Tick -= OnTimerTick;
                _timer = null;
            }

            if (_source != null)
            {
                _source.RemoveHook(WndProc);
                _source.Dispose();
                _source = null;
            }

            _pending.Clear();
            _currentDelayMs = 0;
        }

        public void Dispose() => Stop();

        // ── Mensajes de ventana (hilo de interfaz) ────────────────────────────
        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_taskbarCreatedMessage != 0 && (uint)msg == _taskbarCreatedMessage)
            {
                Raise("Explorer reiniciado", DelayExplorerMs);
            }
            else if (msg == WM_DISPLAYCHANGE)
            {
                Raise("Cambio de pantalla", DelayDisplayMs);
            }
            else if (msg == WM_SETTINGCHANGE && wParam.ToInt64() == SPI_SETWORKAREA)
            {
                Raise("Área de trabajo modificada", DelayWorkAreaMs);
            }
            return IntPtr.Zero;   // no se marca handled: son broadcasts informativos
        }

        // ── Eventos del sistema (llegan en OTRO hilo: se pasan al de interfaz) ─
        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
                Post("Reanudación del sistema", DelayResumeMs);
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            switch (e.Reason)
            {
                case SessionSwitchReason.SessionUnlock:
                case SessionSwitchReason.SessionLogon:
                case SessionSwitchReason.ConsoleConnect:
                case SessionSwitchReason.RemoteConnect:
                    Post("Sesión: " + e.Reason, DelaySessionMs);
                    break;
            }
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs e)
            => Post("Cambio de pantalla", DelayDisplayMs);

        private void Post(string reason, int delayMs)
        {
            var dispatcher = _dispatcher;
            if (dispatcher == null) return;
            dispatcher.BeginInvoke(new Action(() => Raise(reason, delayMs)));
        }

        // ── Debounce (hilo de interfaz) ───────────────────────────────────────
        private void Raise(string reason, int delayMs)
        {
            if (!_started || _timer == null) return;

            // Desde este instante las posiciones de las ventanas no son fiables (Windows las está moviendo).
            PlacementService.Instance.MarkSettling(SettlingWindow);

            _pending.Add(reason);
            _currentDelayMs = Math.Max(_currentDelayMs, delayMs);

            _timer.Stop();
            _timer.Interval = TimeSpan.FromMilliseconds(_currentDelayMs);
            _timer.Start();
        }

        private void OnTimerTick(object? sender, EventArgs e)
        {
            _timer?.Stop();

            string reasons = string.Join(", ", _pending);
            _pending.Clear();
            _currentDelayMs = 0;

            if (reasons.Length == 0) return;

            try
            {
                EnvironmentChanged?.Invoke(reasons);
            }
            catch (Exception ex)
            {
                Logger.Error("Error al reaccionar al cambio del entorno del escritorio.", ex);
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string lpString);
    }
}
