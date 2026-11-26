using System;
using System.IO;
using System.Linq;
using System.Threading;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class PortalFileOperationsTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "kuid-portal-" + Guid.NewGuid().ToString("N"));
        private readonly string _src;
        private readonly string _portal;

        public PortalFileOperationsTests()
        {
            Logger.SetFolderForTesting(Path.Combine(_root, "logs"));
            _src = Path.Combine(_root, "origen");
            _portal = Path.Combine(_root, "portal");
            Directory.CreateDirectory(_src);
            Directory.CreateDirectory(_portal);
        }

        public void Dispose()
        {
            try { Directory.Delete(_root, true); }
            catch (IOException) { /* limpieza best-effort */ }
            catch (UnauthorizedAccessException) { /* idem */ }
        }

        private string File_(string folder, string name, string content = "x")
        {
            string p = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, content);
            return p;
        }

        // ── Nunca sobrescribe ───────────────────────────────────────────────
        [Fact]
        public void Copying_a_file_puts_it_in_the_portal()
        {
            string f = File_(_src, "a.txt", "contenido");

            var r = Assert.Single(PortalFileOperations.CopyInto(new[] { f }, _portal));

            Assert.Equal(CopyOutcome.Copied, r.Outcome);
            Assert.Equal("contenido", File.ReadAllText(Path.Combine(_portal, "a.txt")));
            Assert.True(File.Exists(f));   // es una copia: el original sigue donde estaba
        }

        [Fact]
        public void An_existing_file_is_never_overwritten_the_copy_gets_a_new_name()
        {
            File_(_portal, "a.txt", "ORIGINAL DEL USUARIO");
            string f = File_(_src, "a.txt", "nuevo");

            var r = Assert.Single(PortalFileOperations.CopyInto(new[] { f }, _portal));

            Assert.Equal(CopyOutcome.Copied, r.Outcome);
            Assert.True(r.WasRenamed);
            Assert.Equal("ORIGINAL DEL USUARIO", File.ReadAllText(Path.Combine(_portal, "a.txt")));
            Assert.Equal("nuevo", File.ReadAllText(Path.Combine(_portal, "a (2).txt")));
        }

        [Fact]
        public void Repeated_copies_keep_counting_up()
        {
            string f = File_(_src, "a.txt");

            PortalFileOperations.CopyInto(new[] { f }, _portal);
            PortalFileOperations.CopyInto(new[] { f }, _portal);
            PortalFileOperations.CopyInto(new[] { f }, _portal);

            Assert.Equal(new[] { "a (2).txt", "a (3).txt", "a.txt" },
                         Directory.GetFiles(_portal).Select(Path.GetFileName).OrderBy(x => x).ToArray()!);
        }

        [Fact]
        public void UniqueDestination_handles_files_without_extension_and_folders_with_dots()
        {
            Func<string, bool> taken = p => p.EndsWith("README") || p.EndsWith("Proyecto.v2");

            Assert.EndsWith("README (2)", PortalFileOperations.UniqueDestination(Path.Combine("d", "README"), taken));
            Assert.EndsWith("Proyecto.v2 (2)", PortalFileOperations.UniqueDestination(Path.Combine("d", "Proyecto.v2"), taken, isDirectory: true));
        }

        [Fact]
        public void UniqueDestination_returns_the_same_path_when_it_is_free()
        {
            string p = Path.Combine("d", "libre.txt");
            Assert.Equal(p, PortalFileOperations.UniqueDestination(p, _ => false));
        }

        // ── Carpetas ────────────────────────────────────────────────────────
        [Fact]
        public void A_folder_is_copied_recursively()
        {
            File_(_src, Path.Combine("juego", "a.txt"), "1");
            File_(_src, Path.Combine("juego", "sub", "b.txt"), "2");

            var r = Assert.Single(PortalFileOperations.CopyInto(new[] { Path.Combine(_src, "juego") }, _portal));

            Assert.Equal(CopyOutcome.Copied, r.Outcome);
            Assert.Equal("1", File.ReadAllText(Path.Combine(_portal, "juego", "a.txt")));
            Assert.Equal("2", File.ReadAllText(Path.Combine(_portal, "juego", "sub", "b.txt")));
        }

        [Fact]
        public void A_folder_with_an_existing_name_is_copied_beside_it_not_merged_over_it()
        {
            File_(_portal, Path.Combine("juego", "propio.txt"), "mio");
            File_(_src, Path.Combine("juego", "a.txt"), "1");

            PortalFileOperations.CopyInto(new[] { Path.Combine(_src, "juego") }, _portal);

            Assert.Equal("mio", File.ReadAllText(Path.Combine(_portal, "juego", "propio.txt")));
            Assert.False(File.Exists(Path.Combine(_portal, "juego", "a.txt")));
            Assert.Equal("1", File.ReadAllText(Path.Combine(_portal, "juego (2)", "a.txt")));
        }

        [Fact]
        public void A_folder_is_never_copied_into_itself()
        {
            string folder = Path.Combine(_src, "datos");
            File_(folder, "a.txt");

            var r = Assert.Single(PortalFileOperations.CopyInto(new[] { folder }, folder));

            Assert.Equal(CopyOutcome.SkippedIntoItself, r.Outcome);
            Assert.Single(Directory.GetFileSystemEntries(folder));   // no apareció nada nuevo
        }

        [Fact]
        public void A_folder_is_never_copied_into_one_of_its_own_subfolders()
        {
            // Antes: copia recursiva infinita que llenaba el disco.
            string folder = Path.Combine(_src, "datos");
            string inner = Path.Combine(folder, "dentro", "mas");
            File_(inner, "a.txt");

            var r = Assert.Single(PortalFileOperations.CopyInto(new[] { folder }, inner));

            Assert.Equal(CopyOutcome.SkippedIntoItself, r.Outcome);
            Assert.Single(Directory.GetFileSystemEntries(inner));
        }

        [Fact]
        public void A_sibling_folder_with_a_similar_prefix_is_not_considered_inside()
        {
            string a = Path.Combine(_root, "A");
            string ab = Path.Combine(_root, "AB");
            Directory.CreateDirectory(a);
            Directory.CreateDirectory(ab);

            Assert.False(PortalFileOperations.IsInside(ab, a));
            Assert.True(PortalFileOperations.IsInside(Path.Combine(a, "x"), a));
            Assert.True(PortalFileOperations.IsInside(a, a));
            Assert.True(PortalFileOperations.IsInside(a + Path.DirectorySeparatorChar, a));
        }

        // ── Casos límite ────────────────────────────────────────────────────
        [Fact]
        public void Dropping_a_file_that_is_already_in_the_portal_folder_does_nothing()
        {
            string f = File_(_portal, "a.txt");

            var r = Assert.Single(PortalFileOperations.CopyInto(new[] { f }, _portal));

            Assert.Equal(CopyOutcome.SkippedSamePlace, r.Outcome);
            Assert.Single(Directory.GetFiles(_portal));
        }

        [Fact]
        public void A_missing_source_is_reported_not_thrown()
        {
            var r = Assert.Single(PortalFileOperations.CopyInto(new[] { Path.Combine(_src, "no-existe.txt") }, _portal));
            Assert.Equal(CopyOutcome.SkippedMissing, r.Outcome);
        }

        [Fact]
        public void An_invalid_path_is_reported_as_missing_and_the_rest_are_still_copied()
        {
            string good1 = File_(_src, "uno.txt");
            string good2 = File_(_src, "dos.txt");

            var results = PortalFileOperations.CopyInto(new[] { good1, "mal\0nombre", good2 }, _portal);

            Assert.Equal(3, results.Count);
            Assert.Equal(CopyOutcome.Copied, results[0].Outcome);
            Assert.Equal(CopyOutcome.SkippedMissing, results[1].Outcome);   // una ruta imposible no existe
            Assert.Equal(CopyOutcome.Copied, results[2].Outcome);
        }

        [Fact]
        public void A_real_failure_is_reported_per_item_and_never_thrown()
        {
            string f1 = File_(_src, "uno.txt");
            string f2 = File_(_src, "dos.txt");
            string notAFolder = File_(_root, "soy-un-archivo.txt");   // el "destino" es un archivo: no se puede crear la carpeta

            var results = PortalFileOperations.CopyInto(new[] { f1, f2 }, notAFolder);

            Assert.Equal(2, results.Count);   // el bucle continuó tras el primer fallo
            Assert.Equal(CopyOutcome.Failed, results[0].Outcome);
            Assert.Equal(CopyOutcome.Failed, results[1].Outcome);
            Assert.NotNull(results[0].Error);
            Assert.True(File.Exists(f1));
        }

        [Fact]
        public void Cancellation_stops_before_copying_the_remaining_items()
        {
            string f1 = File_(_src, "uno.txt");
            string f2 = File_(_src, "dos.txt");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var results = PortalFileOperations.CopyInto(new[] { f1, f2 }, _portal, cts.Token);

            Assert.Empty(results);
            Assert.Empty(Directory.GetFileSystemEntries(_portal));
        }

        [Fact]
        public void Cancelling_in_the_middle_of_a_folder_copy_leaves_no_half_copied_folder()
        {
            for (int i = 0; i < 30; i++) File_(_src, Path.Combine("grande", $"f{i}.txt"), new string('x', 1000));
            using var cts = new CancellationTokenSource();
            string big = Path.Combine(_src, "grande");

            // Cancela en cuanto aparece el destino (la copia ya empezó).
            var watcher = new Thread(() =>
            {
                var end = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < end && !Directory.Exists(Path.Combine(_portal, "grande"))) Thread.Sleep(0);
                cts.Cancel();
            });
            watcher.Start();

            PortalFileOperations.CopyInto(new[] { big }, _portal, cts.Token);
            watcher.Join();

            // Sea cual sea el instante exacto: o se completó entera o no queda nada a medias.
            string target = Path.Combine(_portal, "grande");
            if (Directory.Exists(target))
                Assert.Equal(30, Directory.GetFiles(target).Length);
        }

        [Fact]
        public void The_source_files_are_never_modified_or_deleted()
        {
            string f = File_(_src, "a.txt", "intacto");
            File_(_src, Path.Combine("dir", "b.txt"), "tambien");

            PortalFileOperations.CopyInto(new[] { f, Path.Combine(_src, "dir") }, _portal);

            Assert.Equal("intacto", File.ReadAllText(f));
            Assert.Equal("tambien", File.ReadAllText(Path.Combine(_src, "dir", "b.txt")));
        }
    }
}
