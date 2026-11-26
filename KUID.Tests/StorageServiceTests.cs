using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KUID.Models;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    [Collection("Storage")]
    public class StorageServiceTests : StorageTestBase
    {
        // ── Layout: guardar / cargar ────────────────────────────────────────
        [Fact]
        public void SaveLayout_then_LoadLayout_roundtrips_fences_and_groups()
        {
            var fences = new List<FenceData> { Fence("A", 10, 20), Fence("B", 300, 40) };
            fences[0].Shortcuts.Add(new ShortcutData { Name = "Notepad", Path = @"C:\Windows\notepad.exe" });
            var groups = new List<TabGroupData> { new TabGroupData { X = 5, Y = 6, Tabs = { Fence("T1") } } };

            Assert.True(StorageService.SaveLayout(fences, groups));

            var (loaded, error) = StorageService.LoadLayout();
            var (loadedGroups, groupsError) = StorageService.LoadTabGroups();

            Assert.Null(error);
            Assert.Null(groupsError);
            Assert.NotNull(loaded);
            Assert.Equal(2, loaded!.Count);
            Assert.Equal("A", loaded[0].Title);
            Assert.Equal(10, loaded[0].X);
            Assert.Single(loaded[0].Shortcuts);
            Assert.Equal("Notepad", loaded[0].Shortcuts[0].Name);
            Assert.NotNull(loadedGroups);
            Assert.Single(loadedGroups!);
            Assert.Equal("T1", loadedGroups![0].Tabs[0].Title);
        }

        [Fact]
        public void LoadLayout_with_no_files_returns_null_and_no_error()
        {
            var (data, error) = StorageService.LoadLayout();
            Assert.Null(data);
            Assert.Null(error);
        }

        [Fact]
        public void SaveLayout_keeps_previous_good_file_as_bak()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("Primero") });
            StorageService.SaveLayout(new List<FenceData> { Fence("Segundo") });

            Assert.Contains("Segundo", File.ReadAllText(StorageService.LayoutFile));
            Assert.Contains("Primero", File.ReadAllText(StorageService.LayoutFile + ".bak"));
        }

        [Fact]
        public void SaveLayout_leaves_no_temp_files_behind()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("A") }, new List<TabGroupData>());
            Assert.Empty(Directory.GetFiles(StorageService.RootFolder, "*.tmp"));
        }

        // ── Recuperación ────────────────────────────────────────────────────
        [Fact]
        public void LoadLayout_with_corrupt_main_recovers_from_bak_and_reports_it()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("Bueno") });
            StorageService.SaveLayout(new List<FenceData> { Fence("Mas nuevo") });
            File.WriteAllText(StorageService.LayoutFile, "{ esto no es json ");

            var (data, error) = StorageService.LoadLayout();

            Assert.NotNull(error);
            Assert.NotNull(data);
            Assert.Equal("Bueno", data![0].Title);   // el .bak contiene la versión anterior
        }

        [Fact]
        public void LoadLayout_skips_corrupt_dated_backups_and_uses_newest_valid_one()
        {
            string good = "[{\"Title\":\"Viejo pero bueno\"}]";
            WriteRaw(Path.Combine(StorageService.BackupFolder, "layout_20260101_000000.json"), good);
            WriteRaw(Path.Combine(StorageService.BackupFolder, "layout_20260102_000000.json"), "garbage");
            WriteRaw(StorageService.LayoutFile, "garbage");

            var (data, error) = StorageService.LoadLayout();

            Assert.NotNull(data);
            Assert.Equal("Viejo pero bueno", data![0].Title);
            Assert.Contains("layout_20260101_000000.json", error);
        }

        [Fact]
        public void LoadLayout_ignores_tabgroup_backups_when_recovering_fences()
        {
            // Bug anterior: el patrón *.json mezclaba tabgroups_*.json con los respaldos del layout.
            WriteRaw(Path.Combine(StorageService.BackupFolder, "tabgroups_20260105_000000.json"),
                     "[{\"Tabs\":[{\"Title\":\"no soy un fence de primer nivel\"}]}]");
            WriteRaw(StorageService.LayoutFile, "garbage");

            var (data, _) = StorageService.LoadLayout();

            Assert.Null(data);
        }

        [Fact]
        public void LoadLayout_rejects_json_that_is_not_an_array()
        {
            WriteRaw(StorageService.LayoutFile, "{\"Title\":\"objeto suelto\"}");
            var (data, error) = StorageService.LoadLayout();
            Assert.Null(data);
            Assert.NotNull(error);
        }

        [Fact]
        public void LoadLayout_repairs_invalid_values_instead_of_discarding_the_layout()
        {
            WriteRaw(StorageService.LayoutFile,
                "[{\"Title\":\"X\",\"X\":10,\"Y\":20,\"Width\":-5,\"Height\":99999,\"Opacity\":7," +
                "\"BackgroundColor\":\"banana\",\"Shortcuts\":[{\"Name\":\"\",\"Path\":\"b.txt\"},{\"Name\":\"n\",\"Path\":\"\"}]}]");

            var (data, error) = StorageService.LoadLayout();

            Assert.Null(error);
            var f = Assert.Single(data!);
            Assert.Equal(10, f.X);
            Assert.Equal(280, f.Width);
            Assert.Equal(LayoutValidator.MaxSize, f.Height);
            Assert.Equal(1.0, f.Opacity);
            Assert.Equal("#D20A0A18", f.BackgroundColor);
            var sc = Assert.Single(f.Shortcuts);
            Assert.Equal("b", sc.Name);
        }

        // ── Escritura segura ────────────────────────────────────────────────
        [Fact]
        public void Saving_over_a_corrupt_main_keeps_the_good_bak_and_quarantines_the_corrupt_file()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("A") });
            StorageService.SaveLayout(new List<FenceData> { Fence("B") });      // main=B, bak=A
            File.WriteAllText(StorageService.LayoutFile, "GARBAGE-GARBAGE");

            Assert.True(StorageService.SaveLayout(new List<FenceData> { Fence("C") }));

            Assert.Contains("\"C\"", File.ReadAllText(StorageService.LayoutFile));
            // El .bak NO se sobrescribió con el archivo dañado:
            Assert.Contains("\"A\"", File.ReadAllText(StorageService.LayoutFile + ".bak"));
            // y el dañado se conservó para inspección:
            var quarantined = Directory.GetFiles(StorageService.RootFolder, "layout.json.corrupt-*");
            Assert.Single(quarantined);
            Assert.Contains("GARBAGE", File.ReadAllText(quarantined[0]));
        }

        [Fact]
        public void SaveLayout_returns_false_and_keeps_existing_data_when_the_target_cannot_be_written()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("Original") });
            string before = File.ReadAllText(StorageService.LayoutFile);

            // Imposibilitar la escritura del temporal de los grupos: ni layout ni grupos deben cambiar.
            Directory.CreateDirectory(StorageService.TabGroupsFile + ".tmp");

            bool ok = StorageService.SaveLayout(new List<FenceData> { Fence("Nuevo") }, new List<TabGroupData>());

            Assert.False(ok);
            Assert.Equal(before, File.ReadAllText(StorageService.LayoutFile));
        }

        [Fact]
        public void SaveLayout_returns_false_when_the_commit_fails()
        {
            // Un directorio ocupando el nombre del archivo hace imposible el reemplazo.
            Directory.CreateDirectory(StorageService.RootFolder);
            Directory.CreateDirectory(StorageService.LayoutFile);

            Assert.False(StorageService.SaveLayout(new List<FenceData> { Fence("A") }));
            Assert.False(File.Exists(StorageService.LayoutFile + ".tmp"));
        }

        [Fact]
        public void Saving_an_empty_layout_over_content_forces_a_backup_first()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("No perder esto") });

            StorageService.SaveLayout(new List<FenceData>());

            var backups = BackupFiles("layout_*.json");
            Assert.Single(backups);
            Assert.Contains("No perder esto", File.ReadAllText(backups[0]));
        }

        // ── Backups ─────────────────────────────────────────────────────────
        [Fact]
        public void CreateBackup_is_throttled_and_skips_identical_content()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("A") });

            Assert.True(StorageService.CreateBackup(force: true));
            Assert.False(StorageService.CreateBackup());                 // limitado por tiempo
            Assert.False(StorageService.CreateBackup(force: true));      // mismo contenido
            Assert.Single(BackupFiles("layout_*.json"));
        }

        [Fact]
        public void CreateBackup_forced_twice_in_the_same_second_with_changes_keeps_both()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("A") });
            Assert.True(StorageService.CreateBackup(force: true));
            StorageService.SaveLayout(new List<FenceData> { Fence("B") });
            Assert.True(StorageService.CreateBackup(force: true));

            Assert.Equal(2, BackupFiles("layout_*.json").Length);
        }

        [Fact]
        public void CreateBackup_never_backs_up_an_invalid_layout()
        {
            WriteRaw(StorageService.LayoutFile, "garbage");
            Assert.False(StorageService.CreateBackup(force: true));
            Assert.Empty(BackupFiles("layout_*.json"));
        }

        [Fact]
        public void CreateBackup_also_backs_up_tab_groups_with_the_same_stamp()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("A") }, new List<TabGroupData> { new TabGroupData() });
            StorageService.CreateBackup(force: true);

            Assert.Single(BackupFiles("layout_*.json"));
            Assert.Single(BackupFiles("tabgroups_*.json"));
        }

        [Fact]
        public void Backups_are_pruned_to_the_ten_most_recent()
        {
            string old = DateTime.Now.AddDays(-30).ToString("yyyyMMdd");
            for (int i = 0; i < 15; i++)
                WriteRaw(Path.Combine(StorageService.BackupFolder, $"layout_{old}_{i:000000}.json"), "[]");

            StorageService.SaveLayout(new List<FenceData> { Fence("Nuevo") });
            Assert.True(StorageService.CreateBackup(force: true));

            Assert.Equal(10, BackupFiles("layout_*.json").Length);
            // el recién creado sobrevive:
            Assert.Contains(BackupFiles("layout_*.json"),
                f => File.ReadAllText(f).Contains("Nuevo"));
        }

        // ── Import / Export ─────────────────────────────────────────────────
        [Fact]
        public void ImportLayout_rejects_invalid_files_without_touching_current_data()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("Actual") });
            string source = Path.Combine(Root, "malo.json");
            File.WriteAllText(source, "no json");

            Assert.False(StorageService.ImportLayout(source));
            Assert.Contains("Actual", File.ReadAllText(StorageService.LayoutFile));
        }

        [Fact]
        public void ImportLayout_accepts_valid_files_and_backs_up_the_previous_layout()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("Anterior") });
            string source = Path.Combine(Root, "bueno.json");
            File.WriteAllText(source, "[{\"Title\":\"Importado\"}]");

            Assert.True(StorageService.ImportLayout(source));

            Assert.Contains("Importado", File.ReadAllText(StorageService.LayoutFile));
            Assert.Contains(BackupFiles("layout_*.json"), f => File.ReadAllText(f).Contains("Anterior"));
        }

        [Fact]
        public void ExportLayout_returns_false_when_there_is_nothing_to_export_and_true_otherwise()
        {
            string dest = Path.Combine(Root, "export.json");
            Assert.False(StorageService.ExportLayout(dest));

            StorageService.SaveLayout(new List<FenceData> { Fence("A") });
            Assert.True(StorageService.ExportLayout(dest));
            Assert.Contains("\"A\"", File.ReadAllText(dest));
        }

        // ── Grupos de pestañas ──────────────────────────────────────────────
        [Fact]
        public void LoadTabGroups_recovers_from_bak_when_main_is_corrupt()
        {
            var layout = new List<FenceData>();
            StorageService.SaveLayout(layout, new List<TabGroupData> { new TabGroupData { X = 1 } });
            StorageService.SaveLayout(layout, new List<TabGroupData> { new TabGroupData { X = 1 }, new TabGroupData { X = 2 } });
            File.WriteAllText(StorageService.TabGroupsFile, "garbage");

            var (groups, error) = StorageService.LoadTabGroups();

            Assert.NotNull(error);
            Assert.Single(groups!);
        }

        [Fact]
        public void LoadTabGroups_returns_null_without_error_when_none_were_ever_saved()
        {
            var (groups, error) = StorageService.LoadTabGroups();
            Assert.Null(groups);
            Assert.Null(error);
        }

        // ── Settings ────────────────────────────────────────────────────────
        [Fact]
        public void Settings_roundtrip_does_not_duplicate_the_default_organizing_rules()
        {
            int defaults = new AppSettings().OrganizingRules.Count;

            StorageService.SaveSettings(new AppSettings());
            var first = StorageService.LoadSettings();
            StorageService.SaveSettings(first);
            var second = StorageService.LoadSettings();

            Assert.Equal(defaults, first.OrganizingRules.Count);
            Assert.Equal(defaults, second.OrganizingRules.Count);
        }

        [Fact]
        public void LoadSettings_dedupes_rules_already_duplicated_by_older_versions()
        {
            var s = new AppSettings();
            s.OrganizingRules.AddRange(new AppSettings().OrganizingRules);   // 5 + 5 iguales
            StorageService.SaveSettings(s);

            var loaded = StorageService.LoadSettings();

            Assert.Equal(new AppSettings().OrganizingRules.Count, loaded.OrganizingRules.Count);
        }

        [Fact]
        public void LoadSettings_ignores_only_the_invalid_setting_and_keeps_the_rest()
        {
            WriteRaw(StorageService.SettingsFile,
                "{\"AutoSaveInterval\":99,\"EnableSnapping\":false,\"DefaultMode\":\"Banana\"}");

            var s = StorageService.LoadSettings();

            Assert.Equal(99, s.AutoSaveInterval);
            Assert.False(s.EnableSnapping);
            Assert.Equal(FenceMode.Static, s.DefaultMode);
        }

        [Fact]
        public void LoadSettings_with_corrupt_main_uses_the_bak()
        {
            var s1 = new AppSettings { AutoSaveInterval = 45 };
            var s2 = new AppSettings { AutoSaveInterval = 60 };
            StorageService.SaveSettings(s1);
            StorageService.SaveSettings(s2);
            File.WriteAllText(StorageService.SettingsFile, "garbage");

            Assert.Equal(45, StorageService.LoadSettings().AutoSaveInterval);
        }

        [Fact]
        public void LoadSettings_returns_defaults_when_everything_is_missing_or_corrupt()
        {
            Assert.Equal(new AppSettings().AutoSaveInterval, StorageService.LoadSettings().AutoSaveInterval);

            WriteRaw(StorageService.SettingsFile, "garbage");
            Assert.Equal(new AppSettings().AutoSaveInterval, StorageService.LoadSettings().AutoSaveInterval);
        }

        // ── Esquema / migración ─────────────────────────────────────────────
        [Fact]
        public void Legacy_data_is_snapshotted_once_and_stamped_with_the_schema_version()
        {
            WriteRaw(StorageService.LayoutFile, "[{\"Title\":\"De una version anterior\"}]");
            WriteRaw(StorageService.SettingsFile, "{}");

            StorageService.LoadSettings();
            StorageService.LoadLayout();

            var snapshots = Directory.GetDirectories(StorageService.BackupFolder, "pre-schema1_*");
            var snapshot = Assert.Single(snapshots);
            Assert.Contains("De una version anterior", File.ReadAllText(Path.Combine(snapshot, "layout.json")));
            Assert.True(File.Exists(Path.Combine(snapshot, "settings.json")));
            Assert.Contains("\"schemaVersion\": 1", File.ReadAllText(StorageService.MetaFile));

            // Los datos originales siguen intactos y legibles.
            Assert.Contains("De una version anterior", File.ReadAllText(StorageService.LayoutFile));
        }

        [Fact]
        public void A_fresh_install_creates_no_snapshot_but_stamps_the_schema_on_first_save()
        {
            Assert.Null(StorageService.LoadLayout().data);
            Assert.False(Directory.Exists(StorageService.BackupFolder) &&
                         Directory.GetDirectories(StorageService.BackupFolder).Any());

            StorageService.SaveLayout(new List<FenceData> { Fence("A") });
            Assert.True(File.Exists(StorageService.MetaFile));
        }

        [Fact]
        public void Data_from_a_newer_schema_is_not_snapshotted_or_restamped()
        {
            WriteRaw(StorageService.MetaFile, "{\"schemaVersion\": 99}");
            WriteRaw(StorageService.LayoutFile, "[]");

            StorageService.LoadLayout();

            Assert.Contains("99", File.ReadAllText(StorageService.MetaFile));
            Assert.Empty(Directory.Exists(StorageService.BackupFolder)
                ? Directory.GetDirectories(StorageService.BackupFolder)
                : Array.Empty<string>());
        }

        // ── Ubicación por monitor ───────────────────────────────────────────
        [Fact]
        public void Placement_anchors_roundtrip_for_fences_and_tab_groups()
        {
            var anchor = new PlacementAnchor { MonitorDevice = "DISPLAY2", MonitorWidth = 2560, MonitorHeight = 1440, RelX = 0.125, RelY = 0.25 };
            var fence = Fence("Conancla"); fence.Placement = anchor;
            var group = new TabGroupData { Placement = anchor };

            StorageService.SaveLayout(new List<FenceData> { fence }, new List<TabGroupData> { group });

            var loaded = StorageService.LoadLayout().data![0].Placement!;
            var loadedGroup = StorageService.LoadTabGroups().data![0].Placement!;
            Assert.Equal("DISPLAY2", loaded.MonitorDevice);
            Assert.Equal(2560, loaded.MonitorWidth);
            Assert.Equal(0.125, loaded.RelX);
            Assert.Equal(0.25, loadedGroup.RelY);
        }

        [Fact]
        public void Layouts_saved_by_older_versions_without_anchors_still_load()
        {
            WriteRaw(StorageService.LayoutFile, "[{\"Title\":\"Antiguo\",\"X\":-1500,\"Y\":120}]");

            var (data, error) = StorageService.LoadLayout();

            Assert.Null(error);
            var f = Assert.Single(data!);
            Assert.Null(f.Placement);
            Assert.Equal(-1500, f.X);   // las coordenadas negativas (monitor izquierdo) ya no se recortan
        }

        // ── Guardado sin escrituras innecesarias ────────────────────────────
        [Fact]
        public void Saving_identical_content_twice_does_not_touch_the_disk_again()
        {
            var layout = new List<FenceData> { Fence("A") };

            Assert.True(StorageService.SaveLayout(layout));
            Assert.True(StorageService.SaveLayout(layout));

            // Si la 2.ª vez hubiera escrito, habría rotado el .bak
            Assert.False(File.Exists(StorageService.LayoutFile + ".bak"));
        }

        [Fact]
        public void Saving_the_same_content_again_rewrites_a_file_that_was_truncated_outside_the_app()
        {
            var layout = new List<FenceData> { Fence("A") };
            StorageService.SaveLayout(layout);
            File.WriteAllText(StorageService.LayoutFile, "[");   // alguien lo truncó

            Assert.True(StorageService.SaveLayout(layout));

            Assert.Contains("\"A\"", File.ReadAllText(StorageService.LayoutFile));
        }

        [Fact]
        public void Saving_the_same_content_again_recreates_a_file_that_was_deleted()
        {
            var layout = new List<FenceData> { Fence("A") };
            StorageService.SaveLayout(layout);
            File.Delete(StorageService.LayoutFile);

            Assert.True(StorageService.SaveLayout(layout));
            Assert.True(File.Exists(StorageService.LayoutFile));
        }

        [Fact]
        public void SaveLayoutSerialized_writes_the_same_result_as_SaveLayout()
        {
            var layout = new List<FenceData> { Fence("Serializado") };
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(layout, Newtonsoft.Json.Formatting.Indented);

            Assert.True(StorageService.SaveLayoutSerialized(json, null, hasContent: true));

            var (data, error) = StorageService.LoadLayout();
            Assert.Null(error);
            Assert.Equal("Serializado", data![0].Title);
        }

        [Fact]
        public void An_empty_serialized_layout_over_content_still_forces_the_safety_backup()
        {
            StorageService.SaveLayout(new List<FenceData> { Fence("No perder") });

            StorageService.SaveLayoutSerialized("[]", "[]", hasContent: false);

            Assert.Contains(BackupFiles("layout_*.json"), f => File.ReadAllText(f).Contains("No perder"));
        }

        [Fact]
        public void An_import_invalidates_the_unchanged_cache_so_the_next_save_is_not_skipped()
        {
            var layout = new List<FenceData> { Fence("Original") };
            StorageService.SaveLayout(layout);

            string source = Path.Combine(Root, "otro.json");
            File.WriteAllText(source, "[{\"Title\":\"Importado\"}]");
            StorageService.ImportLayout(source);

            Assert.True(StorageService.SaveLayout(layout));   // vuelve a "Original": no puede omitirse

            Assert.Contains("Original", File.ReadAllText(StorageService.LayoutFile));
        }

        [Fact]
        public void Saving_identical_settings_twice_does_not_rewrite_them()
        {
            var s = new AppSettings { AutoSaveInterval = 77 };

            Assert.True(StorageService.SaveSettings(s));
            Assert.True(StorageService.SaveSettings(s));

            Assert.False(File.Exists(StorageService.SettingsFile + ".bak"));
            Assert.Equal(77, StorageService.LoadSettings().AutoSaveInterval);
        }

        [Fact]
        public void Changed_settings_are_written_and_rotate_the_bak()
        {
            StorageService.SaveSettings(new AppSettings { AutoSaveInterval = 30 });
            StorageService.SaveSettings(new AppSettings { AutoSaveInterval = 31 });

            Assert.True(File.Exists(StorageService.SettingsFile + ".bak"));
            Assert.Equal(31, StorageService.LoadSettings().AutoSaveInterval);
        }
    }
}
