using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KUID.Services;
using KUID.Services.Fx;
using KUID.Services.Fx.Runtime;

namespace KUID.Views.FxRenderer
{
    /// <summary>Non-activating, click-through WPF surface for one desktop monitor.</summary>
    internal sealed class DesktopFxSurfaceWindow : Window
    {
        private const int GwlExStyle = -20;
        private const int WsExTransparent = 0x00000020;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExNoActivate = 0x08000000;
        private const int WmDpiChanged = 0x02E0;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpNoOwnerZOrder = 0x0200;

        private MonitorInfo _monitor;
        private HwndSource? _source;
        private bool _hookInstalled;

        public FxRenderVisual RenderVisual { get; }
        public MonitorInfo Monitor => _monitor;
        public bool IsClosed { get; private set; }

        public DesktopFxSurfaceWindow(MonitorInfo monitor)
        {
            _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = false;
            Focusable = false;

            RenderVisual = new FxRenderVisual
            {
                IsHitTestVisible = false,
                Focusable = false,
                ClipToBounds = true
            };
            Content = RenderVisual;

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closed += OnClosed;
            UpdateDipBounds(monitor);
        }

        public void PrepareHandle()
        {
            _ = new WindowInteropHelper(this).EnsureHandle();
            ApplyNativeSurfaceSettings();
        }

        public void UpdateMonitor(MonitorInfo monitor)
        {
            _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
            UpdateDipBounds(monitor);
            ApplyNativeSurfaceSettings();
        }

        public void RefreshNativePlacement() => ApplyNativeSurfaceSettings();

        private void UpdateDipBounds(MonitorInfo monitor)
        {
            double scale = double.IsFinite(monitor.DpiScale) && monitor.DpiScale > 0 ? monitor.DpiScale : 1.0;
            Left = monitor.WorkArea.Left / scale;
            Top = monitor.WorkArea.Top / scale;
            Width = monitor.WorkArea.Width / scale;
            Height = monitor.WorkArea.Height / scale;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _source = (HwndSource?)PresentationSource.FromVisual(this);
            if (_source != null)
            {
                _source.AddHook(WndProc);
                _hookInstalled = true;
            }
            ApplyNativeSurfaceSettings();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            ApplyNativeSurfaceSettings();
            Logger.Info($"Desktop FX: surface shown device='{_monitor.DeviceName}', " +
                $"hwnd=0x{new WindowInteropHelper(this).Handle.ToInt64():X}, topmost={Topmost}, " +
                $"transparent=True, passthrough=True, workArea=({_monitor.WorkArea.Left},{_monitor.WorkArea.Top}," +
                $"{_monitor.WorkArea.Width}x{_monitor.WorkArea.Height}), dpiScale={_monitor.DpiScale:0.###}.");
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            IsClosed = true;
            RenderVisual.SetFrames(Array.Empty<FxRenderFrame>());
            if (_source != null && _hookInstalled)
            {
                _source.RemoveHook(WndProc);
                _hookInstalled = false;
            }
            _source = null;
        }

        private void ApplyNativeSurfaceSettings()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            IntPtr style = GetWindowLongPtr(hwnd, GwlExStyle);
            IntPtr configured = new(style.ToInt64() | WsExTransparent | WsExToolWindow | WsExNoActivate);
            if (configured != style && SetWindowLongPtr(hwnd, GwlExStyle, configured) == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
                Logger.Warn($"Desktop FX: no se pudieron aplicar los estilos click-through HWND=0x{hwnd.ToInt64():X}.");

            PxRect area = _monitor.WorkArea;
            if (area.Width <= 0 || area.Height <= 0) return;
            bool positioned = SetWindowPos(hwnd, IntPtr.Zero, area.Left, area.Top, area.Width, area.Height,
                SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder);
            if (!positioned)
                Logger.Warn($"Desktop FX: SetWindowPos falló para '{_monitor.DeviceName}', " +
                    $"error={Marshal.GetLastWin32Error()}, workArea=({area.Left},{area.Top},{area.Width},{area.Height}).");
        }

        private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == WmDpiChanged)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ApplyNativeSurfaceSettings));
            return IntPtr.Zero;
        }

        private static IntPtr GetWindowLongPtr(IntPtr hwnd, int index)
            => IntPtr.Size == 8 ? GetWindowLongPtr64(hwnd, index) : new IntPtr(GetWindowLong32(hwnd, index));

        private static IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value)
            => IntPtr.Size == 8 ? SetWindowLongPtr64(hwnd, index, value) : new IntPtr(SetWindowLong32(hwnd, index, value.ToInt32()));

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        private static extern int GetWindowLong32(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hwnd, int index, IntPtr value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        private static extern int SetWindowLong32(IntPtr hwnd, int index, int value);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    }
}
