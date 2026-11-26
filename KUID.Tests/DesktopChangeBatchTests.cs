using System.IO;
using System.Linq;
using System.Threading.Tasks;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class DesktopChangeBatchTests
    {
        [Fact]
        public void Every_distinct_event_in_a_burst_is_kept_in_order()
        {
            // Bug anterior: el closure del temporizador solo recordaba el PRIMER evento.
            var b = new DesktopChangeBatch();
            b.Add("a.png", WatcherChangeTypes.Created);
            b.Add("b.pdf", WatcherChangeTypes.Created);
            b.Add("c.docx", WatcherChangeTypes.Created);

            var changes = b.Drain();

            Assert.Equal(new[] { "a.png", "b.pdf", "c.docx" }, changes.Select(c => c.Path).ToArray());
        }

        [Fact]
        public void Drain_empties_the_batch()
        {
            var b = new DesktopChangeBatch();
            b.Add("a", WatcherChangeTypes.Created);

            Assert.Single(b.Drain());
            Assert.Empty(b.Drain());
            Assert.Equal(0, b.PendingCount);
        }

        [Fact]
        public void Duplicated_events_collapse_into_one()
        {
            var b = new DesktopChangeBatch();
            b.Add("a.png", WatcherChangeTypes.Created);
            b.Add("A.PNG", WatcherChangeTypes.Created);   // Windows no distingue mayúsculas

            Assert.Single(b.Drain());
        }

        [Fact]
        public void A_file_created_and_deleted_in_the_same_burst_is_ignored()
        {
            var b = new DesktopChangeBatch();
            b.Add("tmp123.tmp", WatcherChangeTypes.Created);
            b.Add("tmp123.tmp", WatcherChangeTypes.Deleted);

            Assert.Empty(b.Drain());
        }

        [Fact]
        public void A_download_created_with_a_temp_name_and_renamed_becomes_one_Created_with_the_final_name()
        {
            var b = new DesktopChangeBatch();
            b.Add("foto.jpg.crdownload", WatcherChangeTypes.Created);
            b.Add("foto.jpg", WatcherChangeTypes.Renamed, "foto.jpg.crdownload");

            var c = Assert.Single(b.Drain());
            Assert.Equal("foto.jpg", c.Path);
            Assert.Equal(WatcherChangeTypes.Created, c.Type);
        }

        [Fact]
        public void Chained_renames_collapse_into_one_from_the_original_name()
        {
            var b = new DesktopChangeBatch();
            b.Add("b", WatcherChangeTypes.Renamed, "a");
            b.Add("c", WatcherChangeTypes.Renamed, "b");

            var c = Assert.Single(b.Drain());
            Assert.Equal("c", c.Path);
            Assert.Equal("a", c.OldPath);
            Assert.Equal(WatcherChangeTypes.Renamed, c.Type);
        }

        [Fact]
        public void A_rename_back_to_the_original_name_leaves_nothing()
        {
            var b = new DesktopChangeBatch();
            b.Add("b", WatcherChangeTypes.Renamed, "a");
            b.Add("a", WatcherChangeTypes.Renamed, "b");

            Assert.Empty(b.Drain());
        }

        [Fact]
        public void Deleted_then_Created_with_the_same_name_is_an_overwrite_so_only_Created_remains()
        {
            var b = new DesktopChangeBatch();
            b.Add("a.txt", WatcherChangeTypes.Deleted);
            b.Add("a.txt", WatcherChangeTypes.Created);

            var c = Assert.Single(b.Drain());
            Assert.Equal(WatcherChangeTypes.Created, c.Type);
        }

        [Fact]
        public void A_renamed_file_that_is_then_deleted_reports_the_original_as_deleted()
        {
            var b = new DesktopChangeBatch();
            b.Add("new", WatcherChangeTypes.Renamed, "old");
            b.Add("new", WatcherChangeTypes.Deleted);

            var c = Assert.Single(b.Drain());
            Assert.Equal("old", c.Path);
            Assert.Equal(WatcherChangeTypes.Deleted, c.Type);
        }

        [Fact]
        public void Independent_events_for_different_files_are_not_mixed()
        {
            var b = new DesktopChangeBatch();
            b.Add("x.txt", WatcherChangeTypes.Deleted);
            b.Add("y.txt", WatcherChangeTypes.Created);
            b.Add("z2", WatcherChangeTypes.Renamed, "z1");

            Assert.Equal(3, b.Drain().Count);
        }

        [Fact]
        public void Events_added_concurrently_from_many_threads_are_not_lost()
        {
            var b = new DesktopChangeBatch();

            Parallel.For(0, 8, t =>
            {
                for (int i = 0; i < 100; i++) b.Add($"t{t}_f{i}.txt", WatcherChangeTypes.Created);
            });

            Assert.Equal(800, b.Drain().Count);
        }
    }
}
