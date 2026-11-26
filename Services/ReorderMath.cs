using System;
using System.Collections.Generic;

namespace KUID.Services
{
    /// <summary>Rectángulo de un elemento, en las coordenadas de su contenedor.</summary>
    public readonly record struct RectD(double Left, double Top, double Width, double Height)
    {
        public double Right   => Left + Width;
        public double Bottom  => Top + Height;
        public double CenterX => Left + Width / 2;
    }

    /// <summary>Dónde se insertaría un elemento arrastrado y dónde dibujar el indicador.</summary>
    public readonly record struct InsertionPoint(int Index, double LineX, double LineTop, double LineBottom);

    /// <summary>
    /// Geometría para reordenar iconos arrastrando dentro de un panel (disposición tipo WrapPanel:
    /// filas de izquierda a derecha). LÓGICA PURA.
    /// </summary>
    public static class ReorderMath
    {
        private readonly record struct Row(int Start, int End, double Top, double Bottom);

        /// <summary>
        /// Posición de inserción para un puntero en (x, y). <paramref name="items"/> va en orden de
        /// visualización (= orden de la colección). Devuelve null si no hay elementos.
        /// El indicador queda siempre en la fila del puntero, aunque la inserción sea al final de la fila.
        /// </summary>
        public static InsertionPoint? FindInsertion(IReadOnlyList<RectD> items, double x, double y)
        {
            if (items.Count == 0) return null;

            var rows = BuildRows(items);

            // Fila más cercana al puntero (vertical); si está entre dos filas gana la más próxima.
            Row row = rows[0];
            double best = double.MaxValue;
            foreach (var r in rows)
            {
                double distance = y < r.Top ? r.Top - y : y > r.Bottom ? y - r.Bottom : 0;
                if (distance < best) { best = distance; row = r; }
            }

            // Antes del primer elemento de la fila cuyo centro quede a la derecha del puntero.
            for (int i = row.Start; i < row.End; i++)
                if (x < items[i].CenterX)
                    return new InsertionPoint(i, items[i].Left, row.Top, row.Bottom);

            // Si no, al final de esa fila.
            return new InsertionPoint(row.End, items[row.End - 1].Right, row.Top, row.Bottom);
        }

        private static List<Row> BuildRows(IReadOnlyList<RectD> items)
        {
            var rows = new List<Row>();
            int start = 0;
            double top = items[0].Top, bottom = items[0].Bottom;

            for (int i = 1; i < items.Count; i++)
            {
                // Fila nueva cuando el elemento empieza claramente por debajo de la fila actual.
                if (items[i].Top >= top + items[i].Height / 2)
                {
                    rows.Add(new Row(start, i, top, bottom));
                    start = i;
                    top = items[i].Top;
                    bottom = items[i].Bottom;
                }
                else
                {
                    top = Math.Min(top, items[i].Top);
                    bottom = Math.Max(bottom, items[i].Bottom);
                }
            }

            rows.Add(new Row(start, items.Count, top, bottom));
            return rows;
        }

        /// <summary>
        /// Índice final de un elemento tras moverlo desde <paramref name="from"/> a la posición de
        /// inserción <paramref name="insertion"/> (medida con el elemento aún en su sitio). Si coincide
        /// con <paramref name="from"/> no hay movimiento. Devuelve -1 si los datos no son válidos.
        /// </summary>
        public static int FinalIndex(int from, int insertion, int count)
        {
            if (count <= 0 || from < 0 || from >= count) return -1;

            int to = insertion > from ? insertion - 1 : insertion;
            return Math.Min(Math.Max(to, 0), count - 1);
        }
    }
}
