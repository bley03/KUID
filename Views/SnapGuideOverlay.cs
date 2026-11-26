using KUID.Services;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace KUID.Views
{
    /// <summary>
    /// Full-screen transparent overlay that renders live magnetic snap guide lines
    /// during fence drag/resize — replicating the Fences 6 professional snap UX.
    ///
    /// Guide lines appear instantly when a snap is active and disappear 400 ms after
    /// the last movement event, so they never linger.
    ///
    /// Two guide colours:
    ///   • Cyan  (#00D4FF) — alignment snap (edges line up: L↔L, T↔T, R↔R, B↔B)
    ///   • Violet (#A855F7) — coupling snap  (edges touch: L↔R, T↔B, etc.)
    ///   • Green (#22C55E) — screen-edge snap
    ///   • Amber (#F59E0B) — screen-center snap (opcional)
    ///
    /// Singleton — shared by all FencePanels.
    /// </summary>
    public sealed class SnapGuideOverlay : Window
    {
        // ── Singleton ──────────────────────────────────────────────────────────
        private static SnapGuideOverlay? _instance;
        public static SnapGuideOverlay Instance =>
            _instance ??= new SnapGuideOverlay();

        // ── Guide line colours ─────────────────────────────────────────────────
        private static readonly Color ColAlign      = Color.FromArgb(0xE0, 0x00, 0xD4, 0xFF); // cyan
        private static readonly Color ColCouple     = Color.FromArgb(0xE0, 0xA8, 0x55, 0xF7); // violet
        private static readonly Color ColEdge       = Color.FromArgb(0xE0, 0x22, 0xC5, 0x5E); // green
        private static readonly Color ColCenter     = Color.FromArgb(0xF0, 0xF5, 0x9E, 0x0B); // amber — centro de pantalla
        private static readonly Color ColFill       = Color.FromArgb(0x18, 0x00, 0xD4, 0xFF); // cyan tint fill

        // ── UI ─────────────────────────────────────────────────────────────────
        private readonly Canvas _canvas = new();
        private System.Windows.Threading.DispatcherTimer? _hideTimer;

        // ── Native ─────────────────────────────────────────────────────────────
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndAfter,
            int x, int y, int cx, int cy, uint uFlags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int idx);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int idx, int val);

        private static readonly IntPtr HWND_TOPMOST = new(-1);
        private const uint SWP_NOMOVE    = 0x0002;
        private const uint SWP_NOSIZE   = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;

        // ── Constructor ───────────────────────────────────────────────────────
        private SnapGuideOverlay()
        {
            var wa = SystemParameters.WorkArea;
            Left   = wa.Left;
            Top    = wa.Top;
            Width  = wa.Width;
            Height = wa.Height;

            WindowStyle        = WindowStyle.None;
            AllowsTransparency = true;
            Background         = Brushes.Transparent;
            ShowInTaskbar      = false;
            ResizeMode         = ResizeMode.NoResize;
            IsHitTestVisible   = false;
            Topmost            = false;
            Focusable          = false;
            Content            = _canvas;

            Loaded += (_, _) =>
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                int ex = GetWindowLong(hwnd, -20);
                // WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
                ex |= 0x00000020 | 0x00080000 | 0x00000080 | 0x08000000;
                SetWindowLong(hwnd, -20, ex);
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            };
        }

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>
        /// Draw guide lines based on the current snap result.
        /// Call this every WM_MOVING / WM_SIZING with the live snap result.
        /// </summary>
        public void Update(SnapResult snap, Rect moving)
        {
            _canvas.Children.Clear();

            var wa = SystemParameters.WorkArea;

            // ── Tinted fill on the moving panel ──────────────────────────────
            if (snap.HasAny)
            {
                var fill = new Rectangle
                {
                    Width            = moving.Width,
                    Height           = moving.Height,
                    Fill             = new SolidColorBrush(ColFill),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(fill, moving.Left - wa.Left);
                Canvas.SetTop(fill,  moving.Top  - wa.Top);
                _canvas.Children.Add(fill);
            }

            // ── X guide lines ─────────────────────────────────────────────────
            if (snap.SnapX.HasValue && snap.SnapXType == SnapType.Center && snap.GuideX.HasValue)
            {
                // Centro de pantalla: UNA sola línea, sobre el centro (no sobre los bordes del panel).
                DrawVLine(snap.GuideX.Value - wa.Left, ColCenter);
            }
            else if (snap.SnapX.HasValue)
            {
                double x = snap.SnapX.Value - wa.Left;
                var col = snap.SnapXType == SnapType.Align  ? ColAlign
                        : snap.SnapXType == SnapType.Screen ? ColEdge
                        : ColCouple;
                DrawVLine(x, col);
                // also draw the mirrored edge that moved
                double x2 = snap.SnapXType == SnapType.Couple
                          ? (snap.SnapX.Value + moving.Width  - wa.Left)
                          : (snap.SnapX.Value + moving.Width  - wa.Left);
                DrawVLine(x2, col);
            }

            // ── Y guide lines ─────────────────────────────────────────────────
            if (snap.SnapY.HasValue && snap.SnapYType == SnapType.Center && snap.GuideY.HasValue)
            {
                DrawHLine(snap.GuideY.Value - wa.Top, ColCenter);
            }
            else if (snap.SnapY.HasValue)
            {
                double y = snap.SnapY.Value - wa.Top;
                var col = snap.SnapYType == SnapType.Align  ? ColAlign
                        : snap.SnapYType == SnapType.Screen ? ColEdge
                        : ColCouple;
                DrawHLine(y, col);
                double y2 = snap.SnapY.Value + moving.Height - wa.Top;
                DrawHLine(y2, col);
            }

            if (!IsVisible) Show();
            ArmHideTimer();
        }

        /// <summary>Immediately hide guides (call on WM_EXITSIZEMOVE).</summary>
        public void HideNow()
        {
            _hideTimer?.Stop();
            _canvas.Children.Clear();
            if (IsVisible) base.Hide();
        }

        // ── Drawing helpers ───────────────────────────────────────────────────

        private void DrawVLine(double x, Color col)
        {
            var brush = new SolidColorBrush(col);
            // Main guide line — full height
            var line = new Line
            {
                X1 = x, Y1 = 0,
                X2 = x, Y2 = Height,
                Stroke          = brush,
                StrokeThickness = 1.0,
                IsHitTestVisible = false
            };
            _canvas.Children.Add(line);

            // Glow (softer, wider)
            var glow = new Line
            {
                X1 = x, Y1 = 0,
                X2 = x, Y2 = Height,
                Stroke          = new SolidColorBrush(Color.FromArgb(0x30, col.R, col.G, col.B)),
                StrokeThickness = 4.0,
                IsHitTestVisible = false
            };
            _canvas.Children.Add(glow);
        }

        private void DrawHLine(double y, Color col)
        {
            var brush = new SolidColorBrush(col);
            var line = new Line
            {
                X1 = 0,     Y1 = y,
                X2 = Width, Y2 = y,
                Stroke          = brush,
                StrokeThickness = 1.0,
                IsHitTestVisible = false
            };
            _canvas.Children.Add(line);

            var glow = new Line
            {
                X1 = 0,     Y1 = y,
                X2 = Width, Y2 = y,
                Stroke          = new SolidColorBrush(Color.FromArgb(0x30, col.R, col.G, col.B)),
                StrokeThickness = 4.0,
                IsHitTestVisible = false
            };
            _canvas.Children.Add(glow);
        }

        // ── Auto-hide ─────────────────────────────────────────────────────────

        private void ArmHideTimer()
        {
            if (_hideTimer == null)
            {
                _hideTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(400)
                };
                _hideTimer.Tick += (_, _) => HideNow();
            }
            _hideTimer.Stop();
            _hideTimer.Start();
        }
    }

    // ── Snap result ────────────────────────────────────────────────────────────

    /// <summary>What type of snap fired on an axis.</summary>
    public enum SnapType { None, Align, Couple, Screen, Center }

    /// <summary>
    /// Immutable result from <see cref="FenceManager.ComputeSnap"/>.
    /// Carries the new Left/Top to apply AND enough metadata for guide-line rendering.
    /// </summary>
    public sealed class SnapResult
    {
        public static readonly SnapResult Empty = new();

        /// <summary>New Left to apply, or null if no X snap.</summary>
        public double? SnapX { get; init; }
        /// <summary>New Top to apply, or null if no Y snap.</summary>
        public double? SnapY { get; init; }

        /// <summary>Posición de la línea guía cuando el snap es de centro de pantalla (X / Y).</summary>
        public double? GuideX { get; init; }
        public double? GuideY { get; init; }

        public SnapType SnapXType { get; init; } = SnapType.None;
        public SnapType SnapYType { get; init; } = SnapType.None;

        public bool HasAny => SnapX.HasValue || SnapY.HasValue;
    }
}
