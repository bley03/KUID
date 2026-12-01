using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;
using KUID.Models;
using KUID.Services.Fx;

namespace KUID.Services
{
    /// <summary>
    /// Validación y reparación de los datos leídos del disco (layout, grupos de pestañas y ajustes).
    ///
    /// Principio: un archivo con un valor absurdo (NaN, tamaño negativo, color ilegible, lista nula)
    /// NUNCA debe producir un panel invisible, fuera de pantalla o una excepción al construir la UI.
    /// Se repara el campo concreto con un valor seguro y se anota la reparación; no se descarta
    /// el resto de los datos del usuario.
    ///
    /// Es lógica pura (sin acceso a disco ni a la UI), así que se prueba de forma unitaria.
    /// </summary>
    public static class LayoutValidator
    {
        public const double MinWidth  = 60;
        public const double MinHeight = 24;
        public const double MaxSize   = 20000;
        // Win32 usa coordenadas de 16 bits con signo para el escritorio virtual.
        public const double MaxCoordinate = 32768;
        public const double DefaultOpacity = 0.92;
        public const double MinOpacity     = 0.10;

        private static readonly Regex HexColor =
            new Regex("^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$", RegexOptions.Compiled);

        // ── Helpers ───────────────────────────────────────────────────────────
        private static bool NotFinite(double v) => double.IsNaN(v) || double.IsInfinity(v);

        /// <summary>true si el texto es un color que WPF sabe interpretar (hex o nombre).</summary>
        public static bool IsValidColor(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            if (HexColor.IsMatch(value)) return true;
            try { return ColorConverter.ConvertFromString(value) != null; }
            catch (Exception ex)
            {
                Logger.Debug("Color no válido: " + value, ex);
                return false;
            }
        }

        private static void Note(List<string>? notes, string text) => notes?.Add(text);

        /// <summary>true si el ancla de monitor es utilizable (valores finitos, en rango y con resolución plausible).</summary>
        public static bool IsValidAnchor(PlacementAnchor? a)
        {
            if (a == null) return false;
            if (NotFinite(a.RelX) || NotFinite(a.RelY)) return false;
            if (a.RelX < -2 || a.RelX > 2 || a.RelY < -2 || a.RelY > 2) return false;
            if (a.MonitorWidth  < 100 || a.MonitorWidth  > 100000) return false;
            if (a.MonitorHeight < 100 || a.MonitorHeight > 100000) return false;
            return true;
        }

        // ── Fences ────────────────────────────────────────────────────────────
        /// <summary>Repara la lista en sitio. Devuelve el número de reparaciones realizadas.</summary>
        public static int SanitizeFences(List<FenceData> fences, List<string>? notes = null)
        {
            int repairs = 0;

            int nulls = fences.RemoveAll(f => f == null);
            if (nulls > 0) { repairs += nulls; Note(notes, $"{nulls} entrada(s) vacía(s) eliminadas del layout."); }

            foreach (var f in fences)
                repairs += SanitizeFence(f, notes);

            return repairs;
        }

        public static int SanitizeFence(FenceData f, List<string>? notes = null)
        {
            int n = 0;
            string persistedFxRecipeId = f.FxRecipeId?.Trim() ?? string.Empty;
            string label = string.IsNullOrWhiteSpace(f.Title) ? "(sin título)" : f.Title;

            if (f.Title == null) { f.Title = "Nuevo Fence"; n++; Note(notes, $"{label}: título vacío."); }

            // Migrate the legacy Fence recipe id into the separated destination settings.
            if (f.FxConfiguration == null)
            {
                string legacyRecipeId = f.FxRecipeId?.Trim() ?? string.Empty;
                if (!FxLibrary.IsSafeId(legacyRecipeId)) legacyRecipeId = string.Empty;
                f.FxConfiguration = new FxEffectSettings
                {
                    Enabled = legacyRecipeId.Length > 0,
                    RecipeId = legacyRecipeId
                };
                if (legacyRecipeId.Length > 0) { n++; Note(notes, $"{label}: se migró la configuración FX clásica."); }
            }
            n += f.FxConfiguration.Sanitize();
            if (f.FxRecipeId != f.FxConfiguration.RecipeId)
            {
                f.FxRecipeId = f.FxConfiguration.RecipeId;
                n++;
            }

            f.X = FixCoordinate(f.X, 100, label, "X", notes, ref n);
            f.Y = FixCoordinate(f.Y, 100, label, "Y", notes, ref n);
            f.Width = FixSize(f.Width, 280, MinWidth, label, "ancho", notes, ref n);
            f.Height = FixSize(f.Height, 320, MinHeight, label, "alto", notes, ref n);

            if (NotFinite(f.Opacity))
            {
                f.Opacity = DefaultOpacity; n++; Note(notes, $"{label}: opacidad inválida.");
            }
            else if (f.Opacity < MinOpacity || f.Opacity > 1.0)
            {
                f.Opacity = Math.Min(1.0, Math.Max(MinOpacity, f.Opacity)); n++;
                Note(notes, $"{label}: opacidad fuera de rango.");
            }

            if (!IsValidColor(f.BackgroundColor)) { f.BackgroundColor = "#D20A0A18"; n++; Note(notes, $"{label}: color de fondo inválido."); }
            if (!IsValidColor(f.BorderColor))     { f.BorderColor     = "#285B9CF6"; n++; Note(notes, $"{label}: color de borde inválido."); }
            if (!IsValidColor(f.TitleColor))      { f.TitleColor      = "#FF0C0C1E"; n++; Note(notes, $"{label}: color de título inválido."); }

            if (!Enum.IsDefined(typeof(FenceMode), f.Mode))     { f.Mode = FenceMode.Static;  n++; Note(notes, $"{label}: modo inválido."); }
            if (!Enum.IsDefined(typeof(IconSize),  f.IconSize)) { f.IconSize = IconSize.Medium; n++; Note(notes, $"{label}: tamaño de icono inválido."); }

            if (f.AnimationTheme == null) { f.AnimationTheme = "none"; n++; }

            // Personalización de animaciones: color hex válido (o vacío) y multiplicadores dentro de rango.
            string cleanColor = AnimationThemes.NormalizeColor(f.AnimationColor);
            if (cleanColor != (f.AnimationColor ?? string.Empty)) { f.AnimationColor = cleanColor; n++; }
            double animSpeed = AnimationThemes.ClampSpeed(f.AnimationSpeed);
            if (animSpeed != f.AnimationSpeed) { f.AnimationSpeed = animSpeed; n++; }
            double animDensity = AnimationThemes.ClampDensity(f.AnimationDensity);
            if (animDensity != f.AnimationDensity) { f.AnimationDensity = animDensity; n++; }
            double animBright = AnimationThemes.ClampBrightness(f.AnimationBrightness);
            if (animBright != f.AnimationBrightness) { f.AnimationBrightness = animBright; n++; }
            string animLayers = AnimationThemes.NormalizeColorList(f.AnimationLayerColors);
            if (animLayers != (f.AnimationLayerColors ?? string.Empty)) { f.AnimationLayerColors = animLayers; n++; }
            string lk;
            lk = FenceLook.NormH(f.IconAlign);   if (lk != f.IconAlign)  { f.IconAlign = lk;  n++; }
            lk = FenceLook.NormV(f.IconVAlign);  if (lk != f.IconVAlign) { f.IconVAlign = lk; n++; }
            lk = FenceLook.NormLabel(f.LabelMode); if (lk != f.LabelMode) { f.LabelMode = lk; n++; }
            lk = FenceLook.NormH(f.TitleAlign);  if (lk != f.TitleAlign) { f.TitleAlign = lk; n++; }
            lk = FenceLook.NormWeight(f.TitleWeight); if (lk != f.TitleWeight) { f.TitleWeight = lk; n++; }
            lk = FenceLook.NormFont(f.TitleFont);     if (lk != (f.TitleFont ?? string.Empty)) { f.TitleFont = lk; n++; }
            lk = FenceLook.NormFont(f.LabelFont);     if (lk != (f.LabelFont ?? string.Empty)) { f.LabelFont = lk; n++; }
            lk = AnimationThemes.NormalizeColor(f.TitleTextColor); if (lk != (f.TitleTextColor ?? string.Empty)) { f.TitleTextColor = lk; n++; }
            double lw = FenceLook.ClampBorder(f.BorderWidth);       if (lw != f.BorderWidth)    { f.BorderWidth = lw; n++; }
            double lr = FenceLook.ClampRadius(f.CornerRadius);      if (lr != f.CornerRadius)   { f.CornerRadius = lr; n++; }
            double lt = FenceLook.ClampTitleSize(f.TitleFontSize);  if (lt != f.TitleFontSize)  { f.TitleFontSize = lt; n++; }
            lk = SkinStore.SafeName(f.SkinFile);                    if (lk != (f.SkinFile ?? string.Empty)) { f.SkinFile = lk; n++; }
            lk = FenceLook.NormSkinMode(f.SkinMode);                if (lk != f.SkinMode) { f.SkinMode = lk; n++; }
            double ls = FenceLook.ClampSkinSlice(f.SkinSlice);      if (ls != f.SkinSlice) { f.SkinSlice = ls; n++; }
            double lo = FenceLook.ClampSkinOpacity(f.SkinOpacity);  if (lo != f.SkinOpacity) { f.SkinOpacity = lo; n++; }
            double lz = FenceLook.ClampSkinZoom(f.SkinZoom);        if (lz != f.SkinZoom)    { f.SkinZoom = lz; n++; }
            double lox = FenceLook.ClampSkinOffset(f.SkinOffsetX); if (lox != f.SkinOffsetX) { f.SkinOffsetX = lox; n++; }
            double loy = FenceLook.ClampSkinOffset(f.SkinOffsetY); if (loy != f.SkinOffsetY) { f.SkinOffsetY = loy; n++; }
            double lin = FenceLook.ClampSkinInset(f.SkinInset);    if (lin != f.SkinInset)   { f.SkinInset = lin; n++; }
            double animSize = AnimationThemes.ClampSize(f.AnimationSize);
            if (animSize != f.AnimationSize) { f.AnimationSize = animSize; n++; }
            double animWind = AnimationThemes.ClampWind(f.AnimationWind);
            if (animWind != f.AnimationWind) { f.AnimationWind = animWind; n++; }

            // Migrate a pre-FX classic theme once, when the layout has neither a canonical FX
            // configuration nor a previously assigned recipe ID. Keep AnimationTheme unchanged
            // as the compatibility identifier and preserve its old tuning in FxEffectSettings.
            if (string.IsNullOrWhiteSpace(persistedFxRecipeId) && string.IsNullOrWhiteSpace(f.FxConfiguration?.RecipeId) &&
                FxLegacyThemeMigration.TryCreateSettings(f.AnimationTheme, f, out FxEffectSettings migratedFx))
            {
                f.FxConfiguration = migratedFx;
                f.FxRecipeId = migratedFx.RecipeId;
                n++;
                Note(notes, $"{label}: el tema clásico «{f.AnimationTheme}» se migró a KUID FX («{migratedFx.RecipeId}»). Se conserva el identificador original.");
            }

            if (f.IsFolderPortal && string.IsNullOrWhiteSpace(f.FolderPortalPath))
            {
                f.IsFolderPortal = false; n++;
                Note(notes, $"{label}: portal de carpeta sin ruta; se convirtió en fence normal.");
            }

            // Un ancla dañada se descarta: se vuelve a las coordenadas X/Y de siempre.
            if (f.Placement != null && !IsValidAnchor(f.Placement))
            {
                f.Placement = null; n++; Note(notes, $"{label}: ubicación por monitor inválida; se usan X/Y.");
            }

            if (f.Shortcuts == null) { f.Shortcuts = new List<ShortcutData>(); n++; }

            int removed = f.Shortcuts.RemoveAll(s => s == null || string.IsNullOrWhiteSpace(s.Path));
            if (removed > 0) { n += removed; Note(notes, $"{label}: {removed} acceso(s) directo(s) sin ruta eliminados."); }

            foreach (var s in f.Shortcuts)
            {
                if (string.IsNullOrWhiteSpace(s.Name))
                {
                    string trimmed = s.Path.TrimEnd('\\', '/');
                    s.Name = Path.GetFileNameWithoutExtension(trimmed);
                    if (string.IsNullOrWhiteSpace(s.Name)) s.Name = trimmed;
                    n++;
                }
            }

            return n;
        }

        private static double FixCoordinate(double v, double fallback, string label, string axis,
                                            List<string>? notes, ref int repairs)
        {
            if (NotFinite(v))
            {
                repairs++; Note(notes, $"{label}: coordenada {axis} inválida.");
                return fallback;
            }
            if (v < -MaxCoordinate || v > MaxCoordinate)
            {
                repairs++; Note(notes, $"{label}: coordenada {axis} fuera de rango.");
                return Math.Min(MaxCoordinate, Math.Max(-MaxCoordinate, v));
            }
            return v;
        }

        private static double FixSize(double v, double fallback, double min, string label, string what,
                                      List<string>? notes, ref int repairs)
        {
            if (NotFinite(v) || v <= 0)
            {
                repairs++; Note(notes, $"{label}: {what} inválido.");
                return fallback;
            }
            if (v < min || v > MaxSize)
            {
                repairs++; Note(notes, $"{label}: {what} fuera de rango.");
                return Math.Min(MaxSize, Math.Max(min, v));
            }
            return v;
        }

        // ── Grupos de pestañas ────────────────────────────────────────────────
        public static int SanitizeGroups(List<TabGroupData> groups, List<string>? notes = null)
        {
            int repairs = 0;

            int nulls = groups.RemoveAll(g => g == null);
            if (nulls > 0) { repairs += nulls; Note(notes, $"{nulls} grupo(s) vacío(s) eliminados."); }

            foreach (var g in groups)
            {
                const string label = "Grupo de pestañas";

                g.X = FixCoordinate(g.X, 100, label, "X", notes, ref repairs);
                g.Y = FixCoordinate(g.Y, 100, label, "Y", notes, ref repairs);
                g.Width = FixSize(g.Width, 280, MinWidth, label, "ancho", notes, ref repairs);
                g.Height = FixSize(g.Height, 320, MinHeight, label, "alto", notes, ref repairs);

                if (NotFinite(g.Opacity)) { g.Opacity = DefaultOpacity; repairs++; }
                else if (g.Opacity < MinOpacity || g.Opacity > 1.0)
                {
                    g.Opacity = Math.Min(1.0, Math.Max(MinOpacity, g.Opacity)); repairs++;
                }

                if (!Enum.IsDefined(typeof(TabStyle), g.TabStyle)) { g.TabStyle = TabStyle.Rounded; repairs++; }

                if (g.Placement != null && !IsValidAnchor(g.Placement))
                {
                    g.Placement = null; repairs++; Note(notes, "Grupo de pestañas: ubicación por monitor inválida; se usan X/Y.");
                }

                if (g.Tabs == null) { g.Tabs = new List<FenceData>(); repairs++; }
                repairs += SanitizeFences(g.Tabs, notes);

                int maxIndex = Math.Max(0, g.Tabs.Count - 1);
                if (g.ActiveTabIndex < 0 || g.ActiveTabIndex > maxIndex)
                {
                    g.ActiveTabIndex = Math.Min(maxIndex, Math.Max(0, g.ActiveTabIndex)); repairs++;
                    Note(notes, "Grupo de pestañas: pestaña activa fuera de rango.");
                }
            }

            return repairs;
        }

        /// <summary>Normaliza una lista de nombres de proceso: sin nulos, sin «.exe», sin repetidos. Devuelve cuántos cambios hizo.</summary>
        private static int CleanProcessList(Func<List<string>?> get, Action<List<string>> set, List<string>? notes)
        {
            List<string>? current = get();
            if (current == null) { set(new List<string>()); return 1; }

            var cleaned = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string? raw in current)
            {
                string name = ProcessNames.Normalize(raw);
                if (name.Length > 0 && seen.Add(name)) cleaned.Add(name);
            }

            int changes = current.Count - cleaned.Count;
            if (changes > 0) Note(notes, $"{changes} entrada(s) vacías o repetidas eliminadas de una lista de procesos.");
            if (changes > 0 || !current.SequenceEqual(cleaned)) set(cleaned);
            return changes > 0 ? changes : 0;
        }

        // ── Ajustes globales ──────────────────────────────────────────────────
        private static List<string> CleanSwatches(List<string>? list, ref int n)
        {
            var clean = new List<string>();
            foreach (var raw in list ?? new List<string>())
            {
                string h = (raw ?? string.Empty).Trim();
                if (IsValidColor(h) && !clean.Exists(x => string.Equals(x, h, StringComparison.OrdinalIgnoreCase)) && clean.Count < 10)
                    clean.Add(h);
                else n++;
            }
            return clean;
        }

        public static int SanitizeSettings(AppSettings s, List<string>? notes = null)
        {
            int n = 0;
            var d = new AppSettings();

            if (s.AutoSaveInterval <= 0) { s.AutoSaveInterval = d.AutoSaveInterval; n++; Note(notes, "Intervalo de autoguardado inválido."); }
            else if (s.AutoSaveInterval < 5 || s.AutoSaveInterval > 3600)
            {
                s.AutoSaveInterval = Math.Min(3600, Math.Max(5, s.AutoSaveInterval)); n++;
                Note(notes, "Intervalo de autoguardado fuera de rango.");
            }

            if (NotFinite(s.SnapTolerance)) { s.SnapTolerance = d.SnapTolerance; n++; }
            else if (s.SnapTolerance < 0 || s.SnapTolerance > 200)
            {
                s.SnapTolerance = Math.Min(200, Math.Max(0, s.SnapTolerance)); n++;
            }

            if (s.GridColumns < 1 || s.GridColumns > 64) { s.GridColumns = Math.Min(64, Math.Max(1, s.GridColumns)); n++; }
            if (s.GridRows    < 1 || s.GridRows    > 64) { s.GridRows    = Math.Min(64, Math.Max(1, s.GridRows));    n++; }

            if (!IsValidColor(s.DefaultBackground))  { s.DefaultBackground  = d.DefaultBackground;  n++; Note(notes, "Color de fondo por defecto inválido."); }
            if (!IsValidColor(s.GlobalBorderColor))  { s.GlobalBorderColor  = d.GlobalBorderColor;  n++; Note(notes, "Color de borde global inválido."); }
            if (!IsValidColor(s.GlobalTitleColor))   { s.GlobalTitleColor   = d.GlobalTitleColor;   n++; Note(notes, "Color de título global inválido."); }

            if (s.ColorFinishStrength < 0 || s.ColorFinishStrength > 100) { s.ColorFinishStrength = Math.Min(100, Math.Max(0, s.ColorFinishStrength)); n++; }
            { string st = ColorFinishAnim.Norm(s.ColorAnimStyle); if (st != s.ColorAnimStyle) { s.ColorAnimStyle = st; n++; } }
            { double sp = ColorFinishAnim.ClampSpeed(s.ColorAnimSpeed); if (sp != s.ColorAnimSpeed) { s.ColorAnimSpeed = sp; n++; } }
            s.CustomSwatchesBg     = CleanSwatches(s.CustomSwatchesBg, ref n);
            s.CustomSwatchesBorder = CleanSwatches(s.CustomSwatchesBorder, ref n);
            s.CustomSwatchesTitle  = CleanSwatches(s.CustomSwatchesTitle, ref n);

            if (!Enum.IsDefined(typeof(FenceMode), s.DefaultMode))      { s.DefaultMode = d.DefaultMode;         n++; }
            if (!Enum.IsDefined(typeof(IconSize),  s.DefaultIconSize))  { s.DefaultIconSize = d.DefaultIconSize; n++; }

            if (string.IsNullOrWhiteSpace(s.UpdateChannel)) { s.UpdateChannel = d.UpdateChannel; n++; }

            // Desktop FX shares the same destination-settings contract as each Fence. Older flat
            // fields remain mirrored so existing settings files and callers keep working.
            if (s.DesktopFx == null)
            {
                s.DesktopFx = new FxEffectSettings
                {
                    Enabled = s.DesktopFxEnabled,
                    RecipeId = s.DesktopFxRecipeId ?? d.DesktopFxRecipeId,
                    Intensity = s.DesktopFxIntensity,
                    Speed = s.DesktopFxSpeed,
                    Colors = s.DesktopFxColors ?? new()
                };
            }
            n += s.DesktopFx.Sanitize();
            if (s.DesktopFxEnabled != s.DesktopFx.Enabled) { s.DesktopFxEnabled = s.DesktopFx.Enabled; n++; }
            if (s.DesktopFxRecipeId != s.DesktopFx.RecipeId) { s.DesktopFxRecipeId = s.DesktopFx.RecipeId; n++; }
            if (s.DesktopFxIntensity != s.DesktopFx.Intensity) { s.DesktopFxIntensity = s.DesktopFx.Intensity; n++; }
            if (s.DesktopFxSpeed != s.DesktopFx.Speed) { s.DesktopFxSpeed = s.DesktopFx.Speed; n++; }
            if (s.DesktopFxColors == null || !s.DesktopFxColors.SequenceEqual(s.DesktopFx.Colors, StringComparer.OrdinalIgnoreCase))
            {
                s.DesktopFxColors = new(s.DesktopFx.Colors);
                n++;
            }

            // Rendimiento / Gaming (Fase 5): perfil ilegible → Balanced; listas nulas → vacías; sin nulos ni repetidos.
            if (!Enum.IsDefined(typeof(PerformanceProfile), s.PerformanceProfile)) { s.PerformanceProfile = d.PerformanceProfile; n++; Note(notes, "Perfil de rendimiento inválido."); }
            n += CleanProcessList(() => s.GamingProcesses, v => s.GamingProcesses = v, notes);
            n += CleanProcessList(() => s.GamingIgnoredProcesses, v => s.GamingIgnoredProcesses = v, notes);

            // Una fecha de comprobación en el futuro (reloj mal configurado) bloquearía las
            // actualizaciones indefinidamente.
            if (s.LastUpdateCheckUtc > DateTime.UtcNow.AddDays(1))
            {
                s.LastUpdateCheckUtc = DateTime.MinValue; n++;
                Note(notes, "Fecha de última comprobación de actualizaciones en el futuro; se reinició.");
            }

            if (s.OrganizingRules == null)
            {
                s.OrganizingRules = d.OrganizingRules; n++;
            }
            else
            {
                int nulls = s.OrganizingRules.RemoveAll(r => r == null);
                n += nulls;

                foreach (var r in s.OrganizingRules)
                {
                    r.Name             ??= string.Empty;
                    r.TargetFenceTitle ??= string.Empty;
                    r.Extensions       ??= string.Empty;
                }

                // Versiones anteriores duplicaban las reglas por defecto en cada arranque
                // (Json.NET añade a la lista inicial en vez de reemplazarla). Se deduplican.
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int dupes = s.OrganizingRules.RemoveAll(r =>
                    !seen.Add(r.Name + "|" + r.TargetFenceTitle + "|" + r.Extensions));
                if (dupes > 0)
                {
                    n += dupes;
                    Note(notes, $"{dupes} regla(s) de organización duplicadas eliminadas.");
                }
            }

            return n;
        }
    }
}
