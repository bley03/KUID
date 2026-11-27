using System;
using System.IO;
using System.Linq;
using KUID.Services;
using System.Text.Json;
using Xunit;

namespace KUID.Tests
{
    public class StoreCatalogTests
    {
        private static string TempMods() => Path.Combine(Path.GetTempPath(), "kuid_store_" + Guid.NewGuid().ToString("N"), "Mods");

        private static void Cleanup(string modsFolder)
        {
            try { Directory.Delete(Path.GetDirectoryName(modsFolder)!, true); } catch { }
        }

        [Fact]
        public void Catalog_ids_are_unique_and_safe()
        {
            Assert.NotEmpty(StoreCatalog.Items);
            Assert.Equal(StoreCatalog.Items.Count, StoreCatalog.Items.Select(i => i.Id).Distinct().Count());
            Assert.All(StoreCatalog.Items, i => Assert.True(StoreCatalog.IsValidId(i.Id), i.Id));
        }

        [Fact]
        public void Catalog_items_are_valid_free_particle_mods()
        {
            foreach (var i in StoreCatalog.Items)
            {
                Assert.True(i.IsFree, i.Id);
                Assert.True(AnimationThemes.TryParseTypeName(i.Type, out _), $"{i.Id}: tipo «{i.Type}»");
                Assert.Equal(i.Color, AnimationThemes.NormalizeColor(i.Color));
                Assert.True(i.Speed >= AnimationThemes.MinSpeed && i.Speed <= AnimationThemes.MaxSpeed, i.Id);
                Assert.True(i.Density > AnimationThemes.MinDensity && i.Density <= AnimationThemes.MaxDensity, i.Id);
                Assert.False(string.IsNullOrWhiteSpace(i.Name));
            }
        }

        [Fact]
        public void ModJson_is_valid_json_with_expected_fields()
        {
            foreach (var i in StoreCatalog.Items)
            {
                using JsonDocument doc = JsonDocument.Parse(i.ModJson);
                JsonElement o = doc.RootElement;
                Assert.Equal(i.Type, o.GetProperty("Type").GetString());
                Assert.Equal(i.Color, o.GetProperty("Color").GetString());
                Assert.Equal(i.Speed, o.GetProperty("ParticleSpeed").GetDouble(), 3);
                Assert.Equal(i.Density, o.GetProperty("ParticleDensity").GetDouble(), 3);
            }
        }

        [Fact]
        public void Install_then_uninstall_roundtrip()
        {
            string mods = TempMods();
            try
            {
                var item = StoreCatalog.Items[0];
                Assert.False(StoreCatalog.IsInstalled(item, mods));

                Assert.True(StoreCatalog.Install(item, mods, out string err), err);
                Assert.True(StoreCatalog.IsInstalled(item, mods));
                Assert.StartsWith(StoreCatalog.FilePrefix, StoreCatalog.FileNameFor(item));
                Assert.Empty(Directory.GetFiles(mods, "*.tmp"));

                // Reinstalar es idempotente.
                Assert.True(StoreCatalog.Install(item, mods, out _));

                Assert.True(StoreCatalog.Uninstall(item, mods));
                Assert.False(StoreCatalog.IsInstalled(item, mods));
                Assert.True(StoreCatalog.Uninstall(item, mods)); // ya no estaba: sigue siendo true
            }
            finally { Cleanup(mods); }
        }

        [Fact]
        public void Invalid_or_paid_items_are_rejected_without_touching_disk()
        {
            string mods = TempMods();
            try
            {
                var bad  = new StoreItem("../evil", "x", "x", 0, "rain", "#FFFFFF");
                var paid = new StoreItem("de_pago", "x", "x", 1.99, "rain", "#FFFFFF");

                Assert.False(StoreCatalog.Install(bad, mods, out string e1));
                Assert.NotEmpty(e1);
                Assert.False(StoreCatalog.Install(paid, mods, out string e2));
                Assert.NotEmpty(e2);
                Assert.False(Directory.Exists(mods));
                Assert.False(StoreCatalog.Uninstall(bad, mods));
            }
            finally { Cleanup(mods); }
        }

        [Fact]
        public void IsOutdated_detects_changed_catalog_entry()
        {
            string mods = TempMods();
            try
            {
                var item = StoreCatalog.Items[0];
                Assert.False(StoreCatalog.IsOutdated(item, mods));            // no instalado
                Assert.True(StoreCatalog.Install(item, mods, out _));
                Assert.False(StoreCatalog.IsOutdated(item, mods));            // recién instalado: al día

                var changed = item with { Color = "#123456" };                // el autor retocó el color en el catálogo
                Assert.True(StoreCatalog.IsOutdated(changed, mods));
                Assert.True(StoreCatalog.Install(changed, mods, out _));      // «Actualizar»
                Assert.False(StoreCatalog.IsOutdated(changed, mods));
            }
            finally { Cleanup(mods); }
        }

        [Fact]
        public void Find_returns_item_or_null()
        {
            Assert.NotNull(StoreCatalog.Find("aurora_rosa"));
            Assert.Null(StoreCatalog.Find("no_existe"));
            Assert.Null(StoreCatalog.Find(null));
        }

        [Fact]
        public void Store_files_are_listed_as_mods_by_prefix_only()
        {
            // El motor de mods lee «<tema>.kuid»; el id de tema de un artículo es el nombre de archivo sin extensión.
            var item = StoreCatalog.Items[0];
            Assert.Equal("tienda_" + item.Id, Path.GetFileNameWithoutExtension(StoreCatalog.FileNameFor(item)));
        }
    }
}
