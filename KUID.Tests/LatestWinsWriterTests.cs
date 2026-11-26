using System;
using System.Collections.Generic;
using System.Threading;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class LatestWinsWriterTests : IDisposable
    {
        private readonly string _logRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kuid-tests-" + Guid.NewGuid().ToString("N"));

        public LatestWinsWriterTests() => Logger.SetFolderForTesting(_logRoot);

        public void Dispose()
        {
            try { System.IO.Directory.Delete(_logRoot, true); }
            catch (System.IO.IOException) { /* limpieza best-effort */ }
            catch (UnauthorizedAccessException) { /* idem */ }
        }

        private sealed class Item
        {
            public int Id;
            public Item(int id) { Id = id; }
        }

        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        [Fact]
        public void A_submitted_item_is_written_and_Flush_waits_for_it()
        {
            var written = new List<int>();
            using var writer = new LatestWinsWriter<Item>("t1", i => { lock (written) written.Add(i.Id); return true; });

            writer.Submit(new Item(1));

            Assert.True(writer.Flush(Wait));
            lock (written) Assert.Equal(1, written.Count);
        }

        [Fact]
        public void While_a_write_is_in_progress_only_the_latest_pending_item_survives()
        {
            var written = new List<int>();
            var started = new ManualResetEventSlim(false);
            var release = new ManualResetEventSlim(false);

            using var writer = new LatestWinsWriter<Item>("t2", i =>
            {
                if (i.Id == 1) { started.Set(); release.Wait(Wait); }
                lock (written) written.Add(i.Id);
                return true;
            });

            writer.Submit(new Item(1));
            Assert.True(started.Wait(Wait));          // el 1 ya está escribiéndose y bloqueado

            for (int i = 2; i <= 6; i++) writer.Submit(new Item(i));   // 2..5 se descartan
            release.Set();

            Assert.True(writer.Flush(Wait));
            lock (written) Assert.Equal(new[] { 1, 6 }, written.ToArray());
            Assert.Equal(4, writer.SupersededCount);
        }

        [Fact]
        public void Flush_times_out_and_returns_false_if_the_write_is_stuck()
        {
            var release = new ManualResetEventSlim(false);
            var writer = new LatestWinsWriter<Item>("t3", i => { release.Wait(Wait); return true; });
            try
            {
                writer.Submit(new Item(1));
                Assert.False(writer.Flush(TimeSpan.FromMilliseconds(100)));
            }
            finally
            {
                release.Set();
                writer.Dispose();
            }
        }

        [Fact]
        public void An_exception_in_the_writer_is_reported_as_failure_and_the_thread_keeps_working()
        {
            var results = new List<(int id, bool ok)>();
            using var writer = new LatestWinsWriter<Item>("t4",
                i => { if (i.Id == 1) throw new InvalidOperationException("disco lleno"); return true; },
                (item, ok) => { lock (results) results.Add((item.Id, ok)); });

            writer.Submit(new Item(1));
            Assert.True(writer.Flush(Wait));
            writer.Submit(new Item(2));
            Assert.True(writer.Flush(Wait));

            lock (results)
            {
                Assert.Equal(2, results.Count);
                Assert.False(results[0].ok);
                Assert.True(results[1].ok);
            }
        }

        [Fact]
        public void The_completion_callback_receives_the_result_of_each_write()
        {
            bool? last = null;
            using var writer = new LatestWinsWriter<Item>("t5", i => i.Id % 2 == 0, (_, ok) => last = ok);

            writer.Submit(new Item(2)); writer.Flush(Wait);
            Assert.True(last);

            writer.Submit(new Item(3)); writer.Flush(Wait);
            Assert.False(last);
        }

        [Fact]
        public void Dispose_writes_what_is_still_pending()
        {
            int count = 0;
            var writer = new LatestWinsWriter<Item>("t6", i => { Interlocked.Increment(ref count); return true; });
            writer.Submit(new Item(1));

            writer.Dispose();

            Assert.Equal(1, Volatile.Read(ref count));
        }

        [Fact]
        public void Submit_after_Dispose_is_rejected()
        {
            var writer = new LatestWinsWriter<Item>("t7", _ => true);
            writer.Dispose();

            Assert.False(writer.Submit(new Item(1)));
        }

        [Fact]
        public void Flush_with_nothing_pending_returns_immediately()
        {
            using var writer = new LatestWinsWriter<Item>("t8", _ => true);
            Assert.True(writer.Flush(TimeSpan.FromMilliseconds(50)));
        }

        [Fact]
        public void The_final_state_is_always_the_last_submitted_one_under_a_burst()
        {
            int last = -1;
            using var writer = new LatestWinsWriter<Item>("t9", i => { Volatile.Write(ref last, i.Id); Thread.Sleep(1); return true; });

            for (int i = 0; i < 500; i++) writer.Submit(new Item(i));

            Assert.True(writer.Flush(Wait));
            Assert.Equal(499, Volatile.Read(ref last));
            Assert.True(writer.SupersededCount > 0);   // y no se escribieron las 500
        }
    }
}
