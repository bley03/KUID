using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using KUID.Models;
using KUID.Services;
using Newtonsoft.Json;
using Xunit;

namespace KUID.Tests
{
    [Collection("Storage")]   // el Logger es estático: se redirige a una carpeta temporal y no se corre en paralelo con otras pruebas que lo usan
    public class GamingModeServiceTests
    {
        public GamingModeServiceTests()
        {
            Logger.SetFolderForTesting(Path.Combine(Path.GetTempPath(), "kuid-tests-gaming-" + Guid.NewGuid().ToString("N"), "logs"));
        }

        private sealed class FakeProbe : IForegroundProbe
        {
            public ForegroundSnapshot? Next;
            public int Calls;
            public ForegroundSnapshot? Sample() { Calls++; return Next; }
        }

        private static readonly ForegroundSnapshot Game  = new("somegame", true, false, false);
        private static readonly ForegroundSnapshot Desk  = new("chrome", false, true, false);

        private static GamingModeService Make(FakeProbe probe, AppSettings settings) =>
            new GamingModeService(probe, () => settings, Timeout.InfiniteTimeSpan);   // sin reloj: Tick a mano

        [Fact]
        public void Enters_Gaming_after_two_samples_and_leaves_after_three_raising_each_change_once()
        {
            var probe = new FakeProbe();
            var settings = new AppSettings();            // Balanced + automático
            using var svc = Make(probe, settings);
            var changes = new List<PerformanceProfile>();
            svc.PlanChanged += (_, p) => changes.Add(p.Profile);
            svc.Start();

            probe.Next = Game;
            svc.Tick();
            Assert.Equal(PerformanceProfile.Balanced, svc.CurrentPlan.Profile);   // una muestra no basta
            svc.Tick();
            Assert.Equal(PerformanceProfile.Gaming, svc.CurrentPlan.Profile);
            Assert.True(svc.GameActive);
            Assert.Equal("somegame", svc.ActiveProcess);
            svc.Tick(); svc.Tick();                                               // sigue: sin eventos repetidos

            probe.Next = Desk;
            svc.Tick(); svc.Tick();
            Assert.Equal(PerformanceProfile.Gaming, svc.CurrentPlan.Profile);     // aún no sale
            svc.Tick();
            Assert.Equal(PerformanceProfile.Balanced, svc.CurrentPlan.Profile);
            Assert.False(svc.GameActive);
            Assert.Null(svc.ActiveProcess);

            Assert.Equal(new[] { PerformanceProfile.Gaming, PerformanceProfile.Balanced }, changes);
        }

        [Fact]
        public void Explicit_Gaming_profile_applies_immediately_and_never_samples()
        {
            var probe = new FakeProbe { Next = Desk };
            var settings = new AppSettings { PerformanceProfile = PerformanceProfile.Gaming };
            using var svc = Make(probe, settings);
            PerformanceProfile? seen = null;
            svc.PlanChanged += (_, p) => seen = p.Profile;

            svc.Start();
            svc.Tick(); svc.Tick(); svc.Tick();

            Assert.Equal(PerformanceProfile.Gaming, seen);
            Assert.Equal(PerformanceProfile.Gaming, svc.CurrentPlan.Profile);
            Assert.Equal(0, probe.Calls);                 // coste de sondeo = 0
            Assert.Equal(0, svc.SampleCount);
        }

        [Fact]
        public void Auto_detection_off_means_no_sampling_and_no_plan_change()
        {
            var probe = new FakeProbe { Next = Game };
            var settings = new AppSettings { AutoGamingMode = false };
            using var svc = Make(probe, settings);
            svc.Start();
            for (int i = 0; i < 5; i++) svc.Tick();

            Assert.Equal(0, probe.Calls);
            Assert.Equal(PerformanceProfile.Balanced, svc.CurrentPlan.Profile);
        }

        [Fact]
        public void Changing_settings_then_Refresh_switches_plan_and_stops_detection()
        {
            var probe = new FakeProbe { Next = Game };
            var settings = new AppSettings();
            using var svc = Make(probe, settings);
            svc.Start();
            svc.Tick(); svc.Tick();
            Assert.Equal(PerformanceProfile.Gaming, svc.CurrentPlan.Profile);

            settings.PerformanceProfile = PerformanceProfile.PowerSaver;
            svc.Refresh();
            Assert.Equal(PerformanceProfile.PowerSaver, svc.CurrentPlan.Profile);
            Assert.False(svc.GameActive);                 // sin sondeo no hay juego «detectado»

            int callsBefore = probe.Calls;
            svc.Tick();
            Assert.Equal(callsBefore, probe.Calls);
        }

        [Fact]
        public void User_lists_are_applied_on_the_fly()
        {
            var probe = new FakeProbe { Next = new ForegroundSnapshot("MyGame", false, true, false) };  // en ventana
            var settings = new AppSettings { GamingProcesses = new List<string> { "mygame.exe" } };
            using var svc = Make(probe, settings);
            svc.Start();
            svc.Tick(); svc.Tick();
            Assert.True(svc.GameActive);

            // El usuario lo mueve a «ignorados»: deja de contar.
            settings.GamingIgnoredProcesses = new List<string> { "mygame" };
            svc.Tick(); svc.Tick(); svc.Tick();
            Assert.False(svc.GameActive);
        }

        [Fact]
        public void A_throwing_subscriber_does_not_break_the_service()
        {
            var probe = new FakeProbe { Next = Game };
            using var svc = Make(probe, new AppSettings());
            svc.PlanChanged += (_, _) => throw new InvalidOperationException("suscriptor roto");
            svc.Start();
            svc.Tick(); svc.Tick();                       // no debe lanzar
            Assert.Equal(PerformanceProfile.Gaming, svc.CurrentPlan.Profile);
        }

        [Fact]
        public void Stop_resets_game_state_and_Tick_after_Dispose_is_harmless()
        {
            var probe = new FakeProbe { Next = Game };
            var svc = Make(probe, new AppSettings());
            svc.Start();
            svc.Tick(); svc.Tick();
            svc.Stop();
            Assert.False(svc.GameActive);

            svc.Dispose();
            svc.Tick();
            svc.Refresh();                                // ninguna excepción
        }
    }

    public class PerformanceSettingsTests
    {
        [Fact]
        public void Old_settings_files_without_the_new_fields_load_with_safe_defaults()
        {
            var s = JsonConvert.DeserializeObject<AppSettings>("{\"AutoSave\":false}")!;
            Assert.Equal(PerformanceProfile.Balanced, s.PerformanceProfile);
            Assert.True(s.AutoGamingMode);
            Assert.True(s.GamingDetectFullscreen);
            Assert.Empty(s.GamingProcesses);
            Assert.Empty(s.GamingIgnoredProcesses);
            Assert.False(s.AutoSave);                     // lo existente se respeta
        }

        [Fact]
        public void New_fields_survive_a_serialization_round_trip()
        {
            var original = new AppSettings
            {
                PerformanceProfile = PerformanceProfile.PowerSaver,
                AutoGamingMode = false,
                GamingProcesses = new List<string> { "hades2" },
                GamingIgnoredProcesses = new List<string> { "vlc" }
            };
            var copy = JsonConvert.DeserializeObject<AppSettings>(JsonConvert.SerializeObject(original))!;

            Assert.Equal(PerformanceProfile.PowerSaver, copy.PerformanceProfile);
            Assert.False(copy.AutoGamingMode);
            Assert.Equal(new[] { "hades2" }, copy.GamingProcesses);
            Assert.Equal(new[] { "vlc" }, copy.GamingIgnoredProcesses);
        }

        [Fact]
        public void Sanitize_repairs_bad_profile_null_lists_and_messy_entries()
        {
            var s = new AppSettings
            {
                PerformanceProfile = (PerformanceProfile)42,
                GamingProcesses = new List<string> { "Game.EXE", "game", "", " ", "Other" },
                GamingIgnoredProcesses = null!
            };

            int repairs = LayoutValidator.SanitizeSettings(s);

            Assert.True(repairs > 0);
            Assert.Equal(PerformanceProfile.Balanced, s.PerformanceProfile);
            Assert.Equal(new[] { "game", "other" }, s.GamingProcesses);
            Assert.NotNull(s.GamingIgnoredProcesses);
            Assert.Empty(s.GamingIgnoredProcesses);
        }

        [Fact]
        public void Sanitize_leaves_valid_default_settings_untouched()
        {
            Assert.Equal(0, LayoutValidator.SanitizeSettings(new AppSettings()));
        }
    }
}
