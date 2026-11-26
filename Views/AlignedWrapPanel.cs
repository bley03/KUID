using System;
using System.Windows;
using System.Windows.Controls;

namespace KUID.Views
{
    /// <summary>
    /// Como un WrapPanel de celdas uniformes, pero cada fila se coloca a la izquierda, al centro o a la derecha
    /// (también la última fila, que queda centrada aunque tenga menos iconos).
    /// </summary>
    public sealed class AlignedWrapPanel : Panel
    {
        public static readonly DependencyProperty ItemWidthProperty = DependencyProperty.Register(
            nameof(ItemWidth), typeof(double), typeof(AlignedWrapPanel),
            new FrameworkPropertyMetadata(72.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
            nameof(ItemHeight), typeof(double), typeof(AlignedWrapPanel),
            new FrameworkPropertyMetadata(88.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty RowAlignmentProperty = DependencyProperty.Register(
            nameof(RowAlignment), typeof(HorizontalAlignment), typeof(AlignedWrapPanel),
            new FrameworkPropertyMetadata(HorizontalAlignment.Left, FrameworkPropertyMetadataOptions.AffectsArrange));

        public double ItemWidth  { get => (double)GetValue(ItemWidthProperty);  set => SetValue(ItemWidthProperty, value); }
        public double ItemHeight { get => (double)GetValue(ItemHeightProperty); set => SetValue(ItemHeightProperty, value); }
        public HorizontalAlignment RowAlignment
        {
            get => (HorizontalAlignment)GetValue(RowAlignmentProperty);
            set => SetValue(RowAlignmentProperty, value);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double cw = Math.Max(1, ItemWidth), ch = Math.Max(1, ItemHeight);
            foreach (UIElement c in InternalChildren) c.Measure(new Size(cw, ch));

            int n = InternalChildren.Count;
            double width = double.IsInfinity(availableSize.Width) ? Math.Max(1, n) * cw : availableSize.Width;
            int cols = Math.Max(1, (int)Math.Floor(width / cw));
            int rows = n == 0 ? 0 : (n + cols - 1) / cols;
            return new Size(width, rows * ch);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double cw = Math.Max(1, ItemWidth), ch = Math.Max(1, ItemHeight);
            int n = InternalChildren.Count;
            int cols = Math.Max(1, (int)Math.Floor(finalSize.Width / cw));

            for (int i = 0; i < n; i++)
            {
                int row = i / cols, col = i % cols;
                int inRow = Math.Min(cols, n - row * cols);
                double free = Math.Max(0, finalSize.Width - inRow * cw);
                double offset = RowAlignment switch
                {
                    HorizontalAlignment.Center => free / 2,
                    HorizontalAlignment.Right  => free,
                    _                          => 0
                };
                InternalChildren[i].Arrange(new Rect(offset + col * cw, row * ch, cw, ch));
            }
            return finalSize;
        }
    }
}
