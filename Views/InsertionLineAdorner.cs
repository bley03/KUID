using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace KUID.Views
{
    /// <summary>
    /// Línea vertical que indica dónde se insertará el icono que se está arrastrando dentro de su panel.
    /// No recibe clics y no altera la disposición de los iconos.
    /// </summary>
    internal sealed class InsertionLineAdorner : Adorner
    {
        private readonly Pen _pen;
        private double _x, _top, _bottom;

        public InsertionLineAdorner(UIElement adornedElement, Color color) : base(adornedElement)
        {
            IsHitTestVisible = false;

            var brush = new SolidColorBrush(color);
            brush.Freeze();
            _pen = new Pen(brush, 2.5)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap   = PenLineCap.Round
            };
            _pen.Freeze();
        }

        public void SetLine(double x, double top, double bottom)
        {
            if (_x == x && _top == top && _bottom == bottom) return;   // sin repintados innecesarios

            _x = x; _top = top; _bottom = bottom;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            drawingContext.DrawLine(_pen, new Point(_x, _top + 6), new Point(_x, _bottom - 6));
        }
    }
}
