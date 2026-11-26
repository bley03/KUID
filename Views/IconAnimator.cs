using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>Animaciones de los iconos de un panel: hover (Zoom/Lift/Pop/Tilt) y apertura (Pulse/Bounce/Ripple).
    /// Todo vive en el <c>ShortcutGrid</c> de la plantilla; las animaciones son cortas y se sueltan solas.</summary>
    internal static class IconAnimator
    {
        private static void Ensure(Grid grid, out ScaleTransform s, out TranslateTransform t, out RotateTransform r)
        {
            if (grid.RenderTransform is TransformGroup g && g.Children.Count == 3
                && g.Children[0] is ScaleTransform s0
                && g.Children[1] is TranslateTransform t0
                && g.Children[2] is RotateTransform r0)
            { s = s0; t = t0; r = r0; return; }

            s = new ScaleTransform(1, 1);
            t = new TranslateTransform();
            r = new RotateTransform();
            var group = new TransformGroup();
            group.Children.Add(s);
            group.Children.Add(t);
            group.Children.Add(r);
            grid.RenderTransform = group;
            grid.RenderTransformOrigin = new Point(0.5, 0.5);
        }

        private static void SetNow(ScaleTransform s, TranslateTransform t, RotateTransform r, double scale, double lift, double angle)
        {
            s.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            s.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            t.BeginAnimation(TranslateTransform.YProperty, null);
            r.BeginAnimation(RotateTransform.AngleProperty, null);
            s.ScaleX = scale; s.ScaleY = scale; t.Y = lift; r.Angle = angle;
        }

        /// <summary>Entra o sale el ratón. Siempre se animan las tres magnitudes hacia su destino, así cambiar de modo no deja restos.</summary>
        public static void Hover(Grid grid, string hoverMode, bool enter)
        {
            Ensure(grid, out var s, out var t, out var r);
            var (scale, lift, angle) = enter ? IconAnimationModes.HoverTarget(hoverMode) : (1.0, 0.0, 0.0);

            if (!PerformanceState.Current.Animations) { SetNow(s, t, r, scale, lift, angle); return; }

            bool pop = enter && hoverMode == "Pop";
            IEasingFunction ease = pop
                ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 }
                : new QuadraticEase { EasingMode = enter ? EasingMode.EaseOut : EasingMode.EaseIn };
            var dur = new Duration(TimeSpan.FromMilliseconds(pop ? 240 : 150));

            s.BeginAnimation(ScaleTransform.ScaleXProperty,  new DoubleAnimation(scale, dur) { EasingFunction = ease });
            s.BeginAnimation(ScaleTransform.ScaleYProperty,  new DoubleAnimation(scale, dur) { EasingFunction = ease });
            t.BeginAnimation(TranslateTransform.YProperty,   new DoubleAnimation(lift,  dur) { EasingFunction = ease });
            r.BeginAnimation(RotateTransform.AngleProperty,  new DoubleAnimation(angle, dur) { EasingFunction = ease });
        }

        /// <summary>Se abre una aplicación desde el icono (el ratón sigue encima: se vuelve a la pose de hover).</summary>
        public static void Launch(Grid grid, string launchMode, string hoverMode, Color accent)
        {
            if (launchMode == "None" || !PerformanceState.Current.Animations) return;
            Ensure(grid, out var s, out var t, out _);
            var (baseScale, baseLift, _) = IconAnimationModes.HoverTarget(hoverMode);

            switch (launchMode)
            {
                case "Bounce": Bounce(t, baseLift); break;
                case "Ripple": Ripple(grid, accent); break;
                default:       Pulse(s, baseScale); break;
            }
        }

        private static KeyTime At(int ms) => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));

        private static void Pulse(ScaleTransform s, double baseScale)
        {
            var kf = new DoubleAnimationUsingKeyFrames();
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(baseScale * 0.82, At(90),  new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(baseScale * 1.12, At(220), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(baseScale,        At(380), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
            s.BeginAnimation(ScaleTransform.ScaleXProperty, kf);
            s.BeginAnimation(ScaleTransform.ScaleYProperty, kf);
        }

        private static void Bounce(TranslateTransform t, double baseLift)
        {
            var kf = new DoubleAnimationUsingKeyFrames();
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(baseLift - 18, At(130), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(baseLift,      At(560), new BounceEase { EasingMode = EasingMode.EaseOut, Bounces = 2, Bounciness = 2.2 }));
            t.BeginAnimation(TranslateTransform.YProperty, kf);
        }

        private static void Ripple(Grid grid, Color accent)
        {
            double size = 48;
            var margin = new Thickness(0, 2, 0, 0);
            var valign = VerticalAlignment.Top;
            foreach (UIElement child in grid.Children)
                if (child is Border b && b.Name == "IconContainer" && b.ActualWidth > 1)
                { size = b.ActualWidth; margin = b.Margin; valign = b.VerticalAlignment; break; }   // el anillo sigue al icono (arriba o centrado)

            var scale = new ScaleTransform(0.8, 0.8);
            var ring = new Ellipse
            {
                Width = size, Height = size,
                Stroke = new SolidColorBrush(accent), StrokeThickness = 2,
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = valign,
                Margin = margin,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale,
                Opacity = 0.85
            };
            Panel.SetZIndex(ring, 4);
            grid.Children.Add(ring);

            var dur  = new Duration(TimeSpan.FromMilliseconds(480));
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var fade = new DoubleAnimation(0.85, 0.0, dur) { EasingFunction = ease };
            fade.Completed += (_, _) => grid.Children.Remove(ring);   // el anillo se retira solo
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.8, 1.9, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.8, 1.9, dur) { EasingFunction = ease });
            ring.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }
}
