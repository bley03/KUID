using System.Collections.Generic;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class ReorderMathTests
    {
        // Rejilla de 3 columnas con celdas de 80 x 96 y 5 elementos:
        //   [0] [1] [2]
        //   [3] [4]
        private static List<RectD> Grid() => new List<RectD>
        {
            new RectD(0, 0, 80, 96),   new RectD(80, 0, 80, 96),   new RectD(160, 0, 80, 96),
            new RectD(0, 96, 80, 96),  new RectD(80, 96, 80, 96),
        };

        [Fact]
        public void With_no_items_there_is_nowhere_to_insert()
        {
            Assert.Null(ReorderMath.FindInsertion(new List<RectD>(), 10, 10));
        }

        [Fact]
        public void The_pointer_left_of_an_items_center_inserts_before_it()
        {
            var p = ReorderMath.FindInsertion(Grid(), 10, 10)!.Value;
            Assert.Equal(0, p.Index);
            Assert.Equal(0.0, p.LineX);

            var q = ReorderMath.FindInsertion(Grid(), 100, 10)!.Value;   // centro del [1] = 120
            Assert.Equal(1, q.Index);
            Assert.Equal(80.0, q.LineX);
        }

        [Fact]
        public void The_pointer_right_of_an_items_center_inserts_after_it()
        {
            var p = ReorderMath.FindInsertion(Grid(), 130, 10)!.Value;   // pasó el centro del [1]
            Assert.Equal(2, p.Index);
        }

        [Fact]
        public void Past_the_last_item_of_a_row_inserts_at_the_end_of_that_row_and_the_line_stays_in_that_row()
        {
            var p = ReorderMath.FindInsertion(Grid(), 300, 10)!.Value;

            Assert.Equal(3, p.Index);          // índice del primer elemento de la fila siguiente
            Assert.Equal(240.0, p.LineX);      // pero la línea se dibuja al final de la fila 1
            Assert.Equal(0.0, p.LineTop);
            Assert.Equal(96.0, p.LineBottom);
        }

        [Fact]
        public void The_second_row_is_found_by_the_vertical_position()
        {
            var p = ReorderMath.FindInsertion(Grid(), 10, 150)!.Value;

            Assert.Equal(3, p.Index);
            Assert.Equal(0.0, p.LineX);
            Assert.Equal(96.0, p.LineTop);
        }

        [Fact]
        public void Past_the_end_of_the_last_row_inserts_at_the_very_end()
        {
            var p = ReorderMath.FindInsertion(Grid(), 400, 150)!.Value;

            Assert.Equal(5, p.Index);
            Assert.Equal(160.0, p.LineX);
        }

        [Fact]
        public void Pointers_above_or_below_all_rows_use_the_first_or_last_row()
        {
            Assert.Equal(0, ReorderMath.FindInsertion(Grid(), 5, -300)!.Value.Index);
            Assert.Equal(3, ReorderMath.FindInsertion(Grid(), 5, 900)!.Value.Index);
        }

        [Fact]
        public void A_pointer_in_the_gap_between_rows_picks_the_nearest_row()
        {
            var items = new List<RectD>
            {
                new RectD(0, 0, 80, 90), new RectD(80, 0, 80, 90),
                new RectD(0, 100, 80, 90), new RectD(80, 100, 80, 90),
            };

            Assert.Equal(0, ReorderMath.FindInsertion(items, 5, 93)!.Value.Index);   // más cerca de la fila 0
            Assert.Equal(2, ReorderMath.FindInsertion(items, 5, 97)!.Value.Index);   // más cerca de la fila 1
        }

        [Fact]
        public void A_single_item_can_receive_the_pointer_before_or_after_it()
        {
            var one = new List<RectD> { new RectD(0, 0, 80, 96) };

            Assert.Equal(0, ReorderMath.FindInsertion(one, 10, 10)!.Value.Index);
            Assert.Equal(1, ReorderMath.FindInsertion(one, 70, 10)!.Value.Index);
        }

        // ── Índice final tras mover ─────────────────────────────────────────
        [Fact]
        public void Moving_forward_accounts_for_the_removal_of_the_original()
        {
            // [A B C D] mover A a "antes de D" (inserción 3) -> [B C A D]: A termina en el índice 2.
            Assert.Equal(2, ReorderMath.FinalIndex(from: 0, insertion: 3, count: 4));
        }

        [Fact]
        public void Moving_backward_uses_the_insertion_index_as_is()
        {
            // [A B C D] mover D a "antes de B" (inserción 1) -> [A D B C]: D termina en el índice 1.
            Assert.Equal(1, ReorderMath.FinalIndex(from: 3, insertion: 1, count: 4));
        }

        [Fact]
        public void Moving_to_the_very_end_and_the_very_start_work()
        {
            Assert.Equal(3, ReorderMath.FinalIndex(from: 0, insertion: 4, count: 4));
            Assert.Equal(0, ReorderMath.FinalIndex(from: 3, insertion: 0, count: 4));
        }

        [Fact]
        public void Dropping_on_its_own_position_is_no_movement()
        {
            Assert.Equal(2, ReorderMath.FinalIndex(from: 2, insertion: 2, count: 4));   // justo antes de sí mismo
            Assert.Equal(2, ReorderMath.FinalIndex(from: 2, insertion: 3, count: 4));   // justo después de sí mismo
        }

        [Fact]
        public void Invalid_inputs_return_minus_one()
        {
            Assert.Equal(-1, ReorderMath.FinalIndex(-1, 0, 4));
            Assert.Equal(-1, ReorderMath.FinalIndex(4, 0, 4));
            Assert.Equal(-1, ReorderMath.FinalIndex(0, 0, 0));
        }

        [Fact]
        public void Applying_FinalIndex_to_a_list_gives_the_expected_order()
        {
            var list = new List<string> { "A", "B", "C", "D", "E" };

            void Move(int from, int insertion)
            {
                int to = ReorderMath.FinalIndex(from, insertion, list.Count);
                if (to < 0 || to == from) return;
                var item = list[from];
                list.RemoveAt(from);
                list.Insert(to, item);
            }

            Move(0, 5);   // A al final
            Assert.Equal("B,C,D,E,A", string.Join(",", list));

            Move(4, 0);   // A al principio
            Assert.Equal("A,B,C,D,E", string.Join(",", list));

            Move(1, 4);   // B antes de E
            Assert.Equal("A,C,D,B,E", string.Join(",", list));

            Move(2, 3);   // D justo después de sí misma: nada
            Assert.Equal("A,C,D,B,E", string.Join(",", list));
        }
    }
}
