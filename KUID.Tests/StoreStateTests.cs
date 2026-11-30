using System;
using System.IO;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class StoreStateTests
    {
        private static string TempDir() => Path.Combine(Path.GetTempPath(), "kuid_storestate_" + Guid.NewGuid().ToString("N"));

        private static void Cleanup(string dir)
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        [Fact]
        public void Missing_file_starts_empty()
        {
            string dir = TempDir();
            try
            {
                var s = new StoreState(Path.Combine(dir, "store.json"));
                Assert.Empty(s.InstalledIds);
                Assert.False(s.IsInstalled("tormenta"));
                Assert.False(s.IsInstalled(null));
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void Installed_ids_persist_across_instances()
        {
            string dir = TempDir();
            try
            {
                string path = Path.Combine(dir, "sub", "store.json");   // la carpeta se crea sola
                var a = new StoreState(path);
                Assert.True(a.Install("tormenta", out string err), err);
                Assert.True(a.Install("latido", out _));
                Assert.True(a.Uninstall("latido"));
                Assert.Empty(Directory.GetFiles(Path.Combine(dir, "sub"), "*.tmp"));

                var b = new StoreState(path);
                Assert.True(b.IsInstalled("tormenta"));
                Assert.False(b.IsInstalled("latido"));
                Assert.Single(b.InstalledIds);
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void Invalid_ids_are_rejected_and_ignored_when_loading()
        {
            string dir = TempDir();
            try
            {
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "store.json");
                File.WriteAllText(path, "{ \"version\": 1, \"installed\": [\"tormenta\", \"../evil\", \"MAYUS\", 7, null] }");

                var s = new StoreState(path);
                Assert.Equal(new[] { "tormenta" }, s.InstalledIds);

                Assert.False(s.Install("../evil", out string err));
                Assert.NotEmpty(err);
                Assert.False(s.Install(null, out _));
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void Corrupt_file_starts_empty_and_can_be_overwritten()
        {
            string dir = TempDir();
            try
            {
                Directory.CreateDirectory(dir);
                Logger.SetFolderForTesting(Path.Combine(dir, "logs"));
                string path = Path.Combine(dir, "store.json");
                File.WriteAllText(path, "esto no es json {{{");

                var s = new StoreState(path);
                Assert.Empty(s.InstalledIds);
                Assert.True(s.Install("latido", out string err), err);
                Assert.True(new StoreState(path).IsInstalled("latido"));
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void Changed_fires_only_when_something_actually_changes()
        {
            string dir = TempDir();
            try
            {
                var s = new StoreState(Path.Combine(dir, "store.json"));
                int fired = 0;
                s.Changed += () => fired++;

                Assert.True(s.Install("escarcha", out _));
                Assert.Equal(1, fired);
                Assert.True(s.Install("escarcha", out _));      // ya instalado: sin cambio
                Assert.Equal(1, fired);
                Assert.True(s.Uninstall("escarcha"));
                Assert.Equal(2, fired);
                Assert.True(s.Uninstall("escarcha"));           // ya quitado: sin cambio
                Assert.Equal(2, fired);
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void Failed_save_rolls_back_and_does_not_fire_Changed()
        {
            string dir = TempDir();
            try
            {
                Directory.CreateDirectory(dir);
                // La «ruta» del archivo es una carpeta existente: guardar es imposible.
                string path = Path.Combine(dir, "store.json");
                Directory.CreateDirectory(path);

                var s = new StoreState(path);
                int fired = 0;
                s.Changed += () => fired++;

                Assert.False(s.Install("tormenta", out string err));
                Assert.NotEmpty(err);
                Assert.False(s.IsInstalled("tormenta"));
                Assert.Equal(0, fired);
            }
            finally { Cleanup(dir); }
        }
    }
}
