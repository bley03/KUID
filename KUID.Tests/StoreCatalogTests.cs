using System;
using System.IO;
using System.Linq;
using KUID.Services;
using KUID.Services.Fx;
using Newtonsoft.Json.Linq;
using Xunit;

namespace KUID.Tests
{
    public class StoreCatalogTests
    {
        private static string TempDir() => Path.Combine(Path.GetTempPath(), "kuid_store_" + Guid.NewGuid().ToString("N"));

        private static void Cleanup(string dir)
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        private static StoreState NewState(string dir) => new StoreState(Path.Combine(dir, "store.json"));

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
                var o = JObject.Parse(i.ModJson);
                Assert.Equal(i.Type, (string?)o["Type"]);
                Assert.Equal(i.Color, (string?)o["Color"]);
                Assert.Equal(i.Speed, (double)o["ParticleSpeed"]!, 3);
                Assert.Equal(i.Density, (double)o["ParticleDensity"]!, 3);
            }
        }

        [Fact]
        public void Install_then_uninstall_roundtrip_without_touching_mods()
        {
            string dir = TempDir();
            try
            {
                var state = NewState(dir);
                var item = StoreCatalog.Items[0];
                Assert.False(StoreCatalog.IsInstalled(item, state));

                Assert.True(StoreCatalog.Install(item, state, out string err), err);
                Assert.True(StoreCatalog.IsInstalled(item, state));
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
                Assert.False(Directory.Exists(Path.Combine(dir, "Mods")));   // la tienda no usa la carpeta Mods

                // Reinstalar es idempotente.
                Assert.True(StoreCatalog.Install(item, state, out _));

                Assert.True(StoreCatalog.Uninstall(item, state));
                Assert.False(StoreCatalog.IsInstalled(item, state));
                Assert.True(StoreCatalog.Uninstall(item, state)); // ya no estaba: sigue siendo true
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void Invalid_or_paid_items_are_rejected_without_touching_disk()
        {
            string dir = TempDir();
            try
            {
                var state = NewState(dir);
                var bad  = new StoreItem("../evil", "x", "x", 0, "rain", "#FFFFFF");
                var paid = new StoreItem("de_pago", "x", "x", 1.99, "rain", "#FFFFFF");

                Assert.False(StoreCatalog.Install(bad, state, out string e1));
                Assert.NotEmpty(e1);
                Assert.False(StoreCatalog.Install(paid, state, out string e2));
                Assert.NotEmpty(e2);
                Assert.False(File.Exists(Path.Combine(dir, "store.json")));
                Assert.False(StoreCatalog.Uninstall(bad, state));
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void Find_returns_item_or_null()
        {
            Assert.NotNull(StoreCatalog.Find("aurora_rosa"));
            Assert.Null(StoreCatalog.Find("no_existe"));
            Assert.Null(StoreCatalog.Find(null));
        }

        [Theory]
        [InlineData("fxr-tormenta", true, "tormenta")]
        [InlineData("fxr-aurora_rosa", true, "aurora_rosa")]
        [InlineData("fxr-aurora_violeta", true, "aurora_rosa")]
        [InlineData("tienda_lluvia_matrix", true, "lluvia_matrix")]
        [InlineData("fxr-constelacion", false, "")]
        [InlineData("fxr-classic_rain", false, "")]
        [InlineData("fx-rain", false, "")]
        [InlineData("none", false, "")]
        [InlineData(null, false, "")]
        public void Store_themes_are_recognised_and_basic_ones_are_not(string? theme, bool isStore, string expectedId)
        {
            Assert.Equal(isStore, StoreCatalog.TryGetStoreIdFromTheme(theme, out string id));
            Assert.Equal(expectedId, id);
        }

        [Fact]
        public void Store_theme_is_available_only_when_installed_and_basic_ones_always()
        {
            string dir = TempDir();
            try
            {
                var state = NewState(dir);
                Assert.False(StoreCatalog.IsThemeAvailable("fxr-tormenta", state));
                Assert.True(StoreCatalog.IsThemeAvailable("fxr-constelacion", state));
                Assert.True(StoreCatalog.IsThemeAvailable("fx-rain", state));
                Assert.True(StoreCatalog.IsThemeAvailable("none", state));

                Assert.True(state.Install("tormenta", out _));
                Assert.True(StoreCatalog.IsThemeAvailable("fxr-tormenta", state));

                Assert.True(state.Uninstall("tormenta"));
                Assert.False(StoreCatalog.IsThemeAvailable("fxr-tormenta", state));
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void AvailableEntries_hide_uninstalled_store_effects_and_keep_the_basic_ones()
        {
            string dir = TempDir();
            try
            {
                var state = NewState(dir);
                var storeIds = StoreCatalog.AllItems.Select(i => i.Id).ToHashSet();

                var empty = FxLibrary.AvailableEntries(state);
                Assert.DoesNotContain(empty, e => storeIds.Contains(e.Id));
                Assert.Contains(empty, e => e.Id == "constelacion");
                Assert.Equal(FxLibrary.Entries.Count(e => !storeIds.Contains(e.Id)), empty.Count);

                Assert.True(state.Install("lampara_lava", out _));
                Assert.Contains(FxLibrary.AvailableEntries(state), e => e.Id == "lampara_lava");

                // Los paneles siguen pudiendo resolver cualquier receta por su id (también las de la tienda).
                Assert.True(FxLibrary.TryResolve(FxLibrary.ThemeIdFor("tormenta"), null, out _));
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void Legacy_store_mod_files_are_imported_and_removed_but_other_mods_are_left_alone()
        {
            string dir = TempDir();
            try
            {
                string mods = Path.Combine(dir, "Mods");
                Directory.CreateDirectory(mods);
                File.WriteAllText(Path.Combine(mods, "tienda_aurora_rosa.kuid"), "{}");
                File.WriteAllText(Path.Combine(mods, "tienda_aurora_violeta.kuid"), "{}");   // alias histórico → aurora_rosa
                File.WriteAllText(Path.Combine(mods, "tienda_tormenta.kuid"), "{}");
                File.WriteAllText(Path.Combine(mods, "tienda_no_existe.kuid"), "{}");        // no es de la tienda
                File.WriteAllText(Path.Combine(mods, "mi_mod.kuid"), "{}");                  // mod del usuario

                var state = NewState(dir);
                int migrated = StoreCatalog.MigrateLegacyModFiles(mods, state);

                Assert.Equal(3, migrated);
                Assert.True(state.IsInstalled("aurora_rosa"));
                Assert.True(state.IsInstalled("tormenta"));
                Assert.False(state.IsInstalled("no_existe"));
                Assert.False(File.Exists(Path.Combine(mods, "tienda_aurora_rosa.kuid")));
                Assert.False(File.Exists(Path.Combine(mods, "tienda_tormenta.kuid")));
                Assert.True(File.Exists(Path.Combine(mods, "tienda_no_existe.kuid")));
                Assert.True(File.Exists(Path.Combine(mods, "mi_mod.kuid")));

                // Segunda pasada: no hay nada más que importar.
                Assert.Equal(0, StoreCatalog.MigrateLegacyModFiles(mods, state));
                Assert.Equal(0, StoreCatalog.MigrateLegacyModFiles(Path.Combine(dir, "no_hay"), state));
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public void Themes_in_use_are_marked_installed_so_they_are_not_lost_from_the_selector()
        {
            string dir = TempDir();
            try
            {
                var state = NewState(dir);
                int added = StoreCatalog.InstallThemesInUse(
                    new string?[] { "fxr-tormenta", "fxr-constelacion", "fx-rain", "none", null, "fxr-tormenta" }, state);

                Assert.Equal(1, added);
                Assert.True(state.IsInstalled("tormenta"));
                Assert.Single(state.InstalledIds);
            }
            finally { Cleanup(dir); }
        }
    }
}
