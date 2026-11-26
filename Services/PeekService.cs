using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KUID.Views;

namespace KUID.Services
{
    /// <summary>
    /// Peek: el atajo configurable (por defecto Ctrl+Alt+Espacio) trae todos los paneles al frente con un fundido
    /// mientras se mantiene pulsado (o, en modo alternar, hasta volver a pulsarlo) y los devuelve al escritorio.
    /// </summary>
    public class PeekService : IDisposable
    {
        // ── Singleton ──────────────────────────────────────────────────────────
        private static PeekService? _instance;
        public static PeekService Instance => _instance ??= new PeekService();
        private PeekService() { }

        // ── State ──────────────────────────────────────────────────────────────
        private IntPtr _hookHandle  = IntPtr.Zero;
        // The delegate MUST be stored as a field AND pinned via GCHandle.
        // If the GC collects it before UnhookWindowsHookEx, Windows calls into
        // freed memory → AccessViolationException crash.
        private LowLevelKeyboardProc? _hookProc;
        private System.Runtime.InteropServices.GCHandle _hookProcPin;
        private bool _isPeeking  = false;
        private bool _disposed   = false;

        // Virtual-key codes
        private const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_SHIFT   = 0x10;
        private const int VK_LCTRL  = 0xA2, VK_RCTRL  = 0xA3, VK_CONTROL = 0x11;
        private const int VK_LMENU  = 0xA4, VK_RMENU  = 0xA5, VK_MENU    = 0x12;   // Alt
        private const int VK_LWIN   = 0x5B, VK_RWIN   = 0x5C;
        private const int VK_MASK   = 0xE8;   // tecla «sin asignar»: sirve para enmascarar el toque de un modificador
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN   = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_KEYUP     = 0x0101;
        private const int WM_SYSKEYUP  = 0x0105;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        // Marca de las pulsaciones que inyecta KUID (dwExtraInfo): el gancho las ignora para no reaccionar a sí mismo.
        private static readonly UIntPtr MaskTag    = new UIntPtr(0x4B554944);   // «KUID»
        private static readonly IntPtr  MaskTagPtr = new IntPtr(0x4B554944);

        // Atajo vigente (se relee con RefreshHotkey al cambiarlo en Configuración).
        private PeekHotkey _hotkey = PeekHotkey.Default;
        private bool _toggleMode;
        private bool _swallowingKey;   // la tecla principal está pulsada: se tragan sus repeticiones y su soltado

        // Animation durations
        private static readonly Duration FadeInDuration  = new Duration(TimeSpan.FromMilliseconds(180));
        private static readonly Duration FadeOutDuration = new Duration(TimeSpan.FromMilliseconds(250));

        // HWND_TOPMOST / HWND_BOTTOM
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_BOTTOM  = new IntPtr(1);
        private const uint SWP_NOMOVE     = 0x0002;
        private const uint SWP_NOSIZE     = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;

        // ── Public API ─────────────────────────────────────────────────────────
        /// <summary>Relee el atajo y el modo (mantener / alternar) de los ajustes. Se llama al arrancar y al cambiarlos.</summary>
        public void RefreshHotkey()
        {
            var settings = FenceManager.Instance.Settings;
            _hotkey     = PeekHotkey.ResolveOrDefault(settings.PeekHotkey);
            _toggleMode = settings.PeekToggle;
            _swallowingKey = false;
            if (_isPeeking && !_toggleMode) Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(EndPeek));
        }

        /// <summary>Muestra los paneles unos segundos (para quien prefiere el ratón: ítem «Mostrar paneles» de la bandeja).</summary>
        public void PeekBriefly(int milliseconds = 2500)
        {
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isPeeking || !FenceManager.Instance.Settings.PeekEnabled) return;
                BeginPeek();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
                timer.Tick += (_, _) => { timer.Stop(); EndPeek(); };
                timer.Start();
            }));
        }

        public void Start()
        {
            if (_hookHandle != IntPtr.Zero) return;
            RefreshHotkey();

            _hookProc    = HookCallback;
            // Pin the delegate so the GC cannot move or collect it
            // while the unmanaged hook holds a function pointer to it.
            _hookProcPin = System.Runtime.InteropServices.GCHandle.Alloc(_hookProc);
            _hookHandle  = SetWindowsHookEx(WH_KEYBOARD_LL, _hookProc,
                               GetModuleHandle(null), 0);

            if (_hookHandle == IntPtr.Zero)
            {
                // Hook failed — free pin and clean up
                _hookProcPin.Free();
                _hookProc = null;
                Logger.Warn("PeekService: SetWindowsHookEx falló; Peek no estará disponible.");
            }
        }

        public void Stop()
        {
            if (_hookHandle == IntPtr.Zero) return;

            // Unhook first, THEN free the pin.
            // Freeing before unhooking = crash if Windows fires the hook between both lines.
            UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;

            if (_hookProcPin.IsAllocated)
                _hookProcPin.Free();

            _hookProc = null;

            if (_isPeeking)
                Application.Current?.Dispatcher.Invoke(() => EndPeek());
        }

        // ── Hook callback ──────────────────────────────────────────────────────
        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode < 0) return CallNextHookEx(_hookHandle, nCode, wParam, lParam);

            // Pulsaciones inyectadas por KUID (enmascarado de modificadores): se dejan pasar sin tocarlas.
            if (Marshal.ReadIntPtr(lParam, 16) == MaskTagPtr)   // KBDLLHOOKSTRUCT.dwExtraInfo (x64: desplazamiento 16)
                return CallNextHookEx(_hookHandle, nCode, wParam, lParam);

            int vkCode = Marshal.ReadInt32(lParam);
            int msg    = wParam.ToInt32();
            bool isDown = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            bool isUp   = msg == WM_KEYUP   || msg == WM_SYSKEYUP;

            // Peek desactivado en Configuración: el teclado no se toca (antes seguía tragándose Win+Espacio).
            if (!FenceManager.Instance.Settings.PeekEnabled)
            {
                _swallowingKey = false;
                return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            // ── Tecla principal del atajo ─────────────────────────────────────
            if (vkCode == _hotkey.VirtualKey)
            {
                if (isDown)
                {
                    if (_swallowingKey || _hotkey.ModifiersMatch(IsCtrlDown(), IsAltDown(), IsShiftDown(), IsWinDown()))
                    {
                        // Se tragan TAMBIÉN las repeticiones de la tecla (antes pasaban al sistema: Windows las
                        // interpretaba como Win+Espacio y cambiaba el idioma).
                        bool first = !_swallowingKey;
                        _swallowingKey = true;
                        if (first)
                        {
                            MaskModifierTap();
                            // (Dos grupos de métodos en un «?:» no tienen tipo común: se elige la acción con un if.)
                            Action trigger = BeginPeek;
                            if (_toggleMode) trigger = TogglePeek;
                            Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Input, trigger);
                        }
                        return new IntPtr(1);
                    }
                }
                else if (isUp && _swallowingKey)
                {
                    _swallowingKey = false;
                    if (!_toggleMode)
                        Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(EndPeek));
                    return new IntPtr(1);
                }
            }

            // ── Modo mantener: soltar un modificador del atajo termina el Peek ─
            if (isUp && _isPeeking && !_toggleMode && IsRequiredModifier(vkCode))
            {
                Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(EndPeek));
            }

            return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        // Estado real de los modificadores (GetAsyncKeyState no se desincroniza si se pierde un evento de soltado).
        private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
        private static bool IsCtrlDown()  => IsDown(VK_LCTRL)  || IsDown(VK_RCTRL);
        private static bool IsAltDown()   => IsDown(VK_LMENU)  || IsDown(VK_RMENU);
        private static bool IsShiftDown() => IsDown(VK_LSHIFT) || IsDown(VK_RSHIFT);
        private static bool IsWinDown()   => IsDown(VK_LWIN)   || IsDown(VK_RWIN);

        private bool IsRequiredModifier(int vk) =>
            (_hotkey.Ctrl  && (vk == VK_LCTRL  || vk == VK_RCTRL  || vk == VK_CONTROL)) ||
            (_hotkey.Alt   && (vk == VK_LMENU  || vk == VK_RMENU  || vk == VK_MENU))    ||
            (_hotkey.Shift && (vk == VK_LSHIFT || vk == VK_RSHIFT || vk == VK_SHIFT))   ||
            (_hotkey.Win   && (vk == VK_LWIN   || vk == VK_RWIN));

        /// <summary>
        /// Como la tecla principal se traga, Windows ve el modificador «pulsado y soltado a solas» y reacciona
        /// (Win → abre el menú Inicio; Alt → activa la barra de menús; Ctrl+Shift → cambia el idioma).
        /// Una pulsación de una tecla sin asignar en medio lo evita. Va marcada para que el gancho la ignore.
        /// </summary>
        private static void MaskModifierTap()
        {
            keybd_event((byte)VK_MASK, 0, 0, MaskTag);
            keybd_event((byte)VK_MASK, 0, KEYEVENTF_KEYUP, MaskTag);
        }

        private void TogglePeek()
        {
            if (_isPeeking) EndPeek(); else BeginPeek();
        }

        // ── Peek Begin ────────────────────────────────────────────────────────
        private void BeginPeek()
        {
            if (_isPeeking) return;
            if (!FenceManager.Instance.Settings.PeekEnabled) return;   // desactivado desde Configuración
            _isPeeking = true;

            foreach (var fence in FenceManager.Instance.Fences)
                fence.PeekShow(FadeInDuration);
            foreach (var group in FenceManager.Instance.TabGroups)
                group.PeekShow(FadeInDuration);
        }

        // ── Peek End ──────────────────────────────────────────────────────────
        private void EndPeek()
        {
            if (!_isPeeking) return;
            _isPeeking = false;

            foreach (var fence in FenceManager.Instance.Fences)
                fence.PeekHide(FadeOutDuration);
            foreach (var group in FenceManager.Instance.TabGroups)
                group.PeekHide(FadeOutDuration);
        }

        // ── Dispose ───────────────────────────────────────────────────────────
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }

        // ── Native API ────────────────────────────────────────────────────────
        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook,
            LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode,
            IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string? lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndAfter,
            int x, int y, int cx, int cy, uint uFlags);
    }
}
