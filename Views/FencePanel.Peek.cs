using KUID.Models;
using KUID.Services;
using FontAwesome.Sharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace KUID.Views
{
    public partial class FencePanel
    {
        // ── Peek ───────────────────────────────────────────────────────────────
        /// <summary>Bring this fence to the front with a fade-in (called by PeekService).</summary>
        public void PeekShow(Duration fadeIn)
        {
            if (_isPeeking) return;
            _isPeeking         = true;
            _opacityBeforePeek = Opacity;

            var hwnd = new WindowInteropHelper(this).Handle;

            // Bring above all normal windows
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

            // Fade to full opacity
            var anim = new DoubleAnimation(_opacityBeforePeek, 1.0, fadeIn)
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            BeginAnimation(OpacityProperty, anim);
        }

        /// <summary>Return this fence to the desktop with a fade-out (called by PeekService).</summary>
        public void PeekHide(Duration fadeOut)
        {
            if (!_isPeeking) return;
            _isPeeking = false;

            var hwnd = new WindowInteropHelper(this).Handle;

            var anim = new DoubleAnimation(1.0, _opacityBeforePeek, fadeOut)
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            };
            anim.Completed += (_, _) =>
            {
                // Return to desktop layer once animation finishes
                PushToBottom(hwnd);
                // Clear animation so Opacity property is writable again
                BeginAnimation(OpacityProperty, null);
                Opacity = _opacityBeforePeek;
            };
            BeginAnimation(OpacityProperty, anim);
        }

        private void AutoRoll_Expand(object sender, MouseEventArgs e)
        {
            _autoRollCollapseTimer?.Stop();
            if (_isCollapsed || _isAnimatingCollapse)
            {
                ExpandContent(animate: true);
            }
        }

        private void AutoRoll_Collapse(object sender, MouseEventArgs e)
        {
            if (!_isPinned && !_interaction.IsBusy)
            {
                ScheduleAutoRollCollapse();
            }
        }

        private void ExpandContent(bool animate)
        {
            _autoRollCollapseTimer?.Stop();
            _isAnimatingCollapse = false;
            _collapseToken = null;   // invalida el callback de un colapso en curso: si no, al terminar dejaba el contenido oculto con el panel abierto (panel «en blanco»)
            var expandToken = _expandToken = new object();

            // Releases any WPF animation hold on Height
            BeginAnimation(HeightProperty, null);

            _isCollapsed = false;
            ContentBorder.Visibility = Visibility.Visible;

            SetCollapseIcon(false);
            BtnCollapse.ToolTip = "Colapsar";

            // Guard: ensure _expandedHeight is sensible and never crushed
            if (_expandedHeight <= TitleBarHeight + 20)
                _expandedHeight = 320;

            double targetHeight = _expandedHeight;

            if (animate)
            {
                _isAnimating = true;
                MinHeight = TitleBarHeight;

                var a = new DoubleAnimation(Height, targetHeight,
                    new Duration(TimeSpan.FromMilliseconds(220)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior   = FillBehavior.Stop
                };
                a.Completed += (_, _) =>
                {
                    if (!ReferenceEquals(expandToken, _expandToken) || _isCollapsed) return;   // un colapso posterior ya tomó el control
                    _isAnimating = false;
                    BeginAnimation(HeightProperty, null);
                    Height = targetHeight;
                    MinHeight = TitleBarHeight + 20;

                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,
                        new Action(RefreshUI));
                };
                BeginAnimation(HeightProperty, a);
            }
            else
            {
                _isAnimating = false;
                Height = targetHeight;
                MinHeight = TitleBarHeight + 20;

                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,
                    new Action(RefreshUI));
            }

            if (animate) PushPanelsBelow();   // no tapar a los panels de debajo
        }

        // Token used to cancel stale CollapseContent Completed callbacks
        private object? _collapseToken;
        private object? _expandToken;

        private void CollapseContent(bool animate)
        {
            _autoRollCollapseTimer?.Stop();
            _isAnimating = false;
            _expandToken = null;   // invalida el callback de una expansión en curso

            // Guard: NEVER overwrite _expandedHeight here!
            // _expandedHeight represents the configured expanded height and must remain intact.
            _isCollapsed = true;
            if (animate) RestorePushedPanels();   // los panels empujados vuelven a su sitio

            SetCollapseIcon(true);
            BtnCollapse.ToolTip = "Expandir";

            if (animate)
            {
                _isAnimatingCollapse = true;
                var token = _collapseToken = new object();
                MinHeight = 0;

                var a = new DoubleAnimation(Height, TitleBarHeight,
                    new Duration(TimeSpan.FromMilliseconds(180)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
                    FillBehavior   = FillBehavior.Stop
                };
                a.Completed += (_, _) =>
                {
                    // Si entretanto se expandió (el ratón volvió a entrar), este callback ya no vale.
                    if (!ReferenceEquals(token, _collapseToken) || !_isCollapsed) return;

                    _isAnimatingCollapse = false;
                    BeginAnimation(HeightProperty, null);
                    MinHeight = 0;
                    Height = TitleBarHeight;
                    MinHeight = TitleBarHeight;
                    ContentBorder.Visibility = Visibility.Collapsed;
                };
                BeginAnimation(HeightProperty, a);
            }
            else
            {
                _isAnimatingCollapse = false;
                BeginAnimation(HeightProperty, null);
                // El MinHeight se baja ANTES que la altura: un panel expandido tiene MinHeight = barra + 20,
                // y WPF fuerza Height a ese mínimo, dejando el panel «a medio cerrar» (barra + 20 px vacíos).
                MinHeight = 0;
                Height = TitleBarHeight;
                MinHeight = TitleBarHeight;
                ContentBorder.Visibility = Visibility.Collapsed;
            }
        }
    }
}
