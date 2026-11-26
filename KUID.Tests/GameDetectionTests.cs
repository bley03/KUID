using System.Collections.Generic;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class GameDetectionTests
    {
        private static readonly HashSet<string> None = new();

        private static ForegroundSnapshot Snap(string proc, bool covers = false, bool caption = true, bool own = false) =>
            new(proc, covers, caption, own);

        // ── Nombres ─────────────────────────────────────────────────────────
        [Theory]
        [InlineData("Game.EXE ", "game")]
        [InlineData("  Hades2", "hades2")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void Normalize_strips_exe_trims_and_lowercases(string? input, string expected)
        {
            Assert.Equal(expected, ProcessNames.Normalize(input));
        }

        [Fact]
        public void NormalizeAll_tolerates_null_empty_and_duplicates()
        {
            Assert.Empty(ProcessNames.NormalizeAll(null));
            var set = ProcessNames.NormalizeAll(new[] { "A.exe", "a", "", null, " b " });
            Assert.Equal(2, set.Count);
            Assert.Contains("a", set);
            Assert.Contains("b", set);
        }

        // ── Candidato a juego ───────────────────────────────────────────────
        [Fact]
        public void Borderless_fullscreen_without_caption_is_a_game()
        {
            Assert.True(GameDetection.IsGameCandidate(Snap("somegame", covers: true, caption: false), None, None, true));
        }

        [Fact]
        public void Maximized_normal_window_is_not_a_game()
        {
            // Maximizada: tiene barra de título (y normalmente no tapa la barra de tareas).
            Assert.False(GameDetection.IsGameCandidate(Snap("chrome", covers: false, caption: true), None, None, true));
            // Incluso si tapa el monitor (barra de tareas oculta), la barra de título la delata.
            Assert.False(GameDetection.IsGameCandidate(Snap("chrome", covers: true, caption: true), None, None, true));
        }

        [Fact]
        public void Fullscreen_detection_can_be_turned_off()
        {
            Assert.False(GameDetection.IsGameCandidate(Snap("somegame", true, false), None, None, detectFullscreen: false));
        }

        [Fact]
        public void Listed_game_counts_even_when_windowed_and_ignored_wins_over_everything()
        {
            var games = new HashSet<string> { "windowedgame", "vlc" };
            var ignored = new HashSet<string> { "vlc" };

            Assert.True(GameDetection.IsGameCandidate(Snap("windowedgame"), games, ignored, true));
            Assert.False(GameDetection.IsGameCandidate(Snap("vlc", true, false), games, ignored, true));
        }

        [Fact]
        public void Windows_shell_own_process_and_missing_data_are_never_games()
        {
            // El escritorio de Windows (explorer) cubre el monitor y no tiene barra de título.
            Assert.False(GameDetection.IsGameCandidate(Snap("explorer", true, false), None, None, true));
            Assert.False(GameDetection.IsGameCandidate(Snap("kuidgame", true, false, own: true),
                                                       new HashSet<string> { "kuidgame" }, None, true));
            Assert.False(GameDetection.IsGameCandidate(null, None, None, true));
        }

        [Fact]
        public void Unknown_process_name_still_allows_fullscreen_detection()
        {
            Assert.True(GameDetection.IsGameCandidate(Snap("", true, false), None, None, true));
        }

        // ── Geometría ───────────────────────────────────────────────────────
        [Fact]
        public void CoversMonitor_exact_slightly_off_and_oversized()
        {
            Assert.True(GameDetection.CoversMonitor(0, 0, 1920, 1080, 0, 0, 1920, 1080));
            Assert.True(GameDetection.CoversMonitor(1, 1, 1919, 1079, 0, 0, 1920, 1080));        // dentro de la tolerancia
            Assert.True(GameDetection.CoversMonitor(-8, -8, 1928, 1088, 0, 0, 1920, 1080));      // marco invisible
        }

        [Fact]
        public void CoversMonitor_rejects_work_area_sized_windows_and_invalid_monitors()
        {
            Assert.False(GameDetection.CoversMonitor(0, 0, 1920, 1040, 0, 0, 1920, 1080));      // maximizada: deja la barra de tareas
            Assert.False(GameDetection.CoversMonitor(0, 0, 800, 600, 0, 0, 1920, 1080));
            Assert.False(GameDetection.CoversMonitor(0, 0, 100, 100, 0, 0, 0, 0));             // monitor inválido
        }

        [Fact]
        public void CoversMonitor_works_on_a_second_monitor_with_negative_origin()
        {
            Assert.True(GameDetection.CoversMonitor(-1920, 0, 0, 1080, -1920, 0, 0, 1080));
            Assert.False(GameDetection.CoversMonitor(0, 0, 1920, 1080, -1920, 0, 0, 1080));     // ventana en OTRO monitor
        }

        // ── Histéresis ──────────────────────────────────────────────────────
        [Fact]
        public void Tracker_needs_consecutive_samples_to_enter()
        {
            var t = new GameStateTracker(enterAfter: 2, exitAfter: 3);
            Assert.False(t.Update(true));
            Assert.False(t.Update(false));   // se rompe la racha
            Assert.False(t.Update(true));
            Assert.True(t.Update(true));
        }

        [Fact]
        public void Tracker_ignores_short_alt_tabs_but_exits_after_a_sustained_absence()
        {
            var t = new GameStateTracker(2, 3);
            t.Update(true); t.Update(true);
            Assert.True(t.Active);

            Assert.True(t.Update(false));    // Alt+Tab breve
            Assert.True(t.Update(false));
            Assert.True(t.Update(true));     // vuelve al juego: la racha de salida se reinicia
            Assert.True(t.Update(false));
            Assert.True(t.Update(false));
            Assert.False(t.Update(false));   // tres seguidas → sale
        }

        [Fact]
        public void Tracker_reset_clears_state()
        {
            var t = new GameStateTracker(1, 1);
            t.Update(true);
            Assert.True(t.Active);
            t.Reset();
            Assert.False(t.Active);
        }
    }
}
