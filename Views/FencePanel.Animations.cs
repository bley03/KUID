using KUID.Models;
using KUID.Services;
using KUID.Services.Fx;
using FontAwesome.Sharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace KUID.Views
{
    public partial class FencePanel
    {
        // ── Animation Engine ───────────────────────────────────────────────────
        private System.Windows.Threading.DispatcherTimer? _animTimer;
        private System.Windows.Controls.Canvas? _animCanvas;

        public void ApplyAnimation(string theme, bool synchronizeFxConfiguration = false)
        {
            AnimationTheme = theme ?? "none";
            StopAnimation();

            if (synchronizeFxConfiguration)
            {
                if (AnimationTheme == "none")
                {
                    FxEffectSettings disabled = FxConfiguration.Copy();
                    disabled.Enabled = false;
                    SetFxConfiguration(disabled);
                    return;
                }
                if (FxLegacyThemeMigration.TryCreateSettings(AnimationTheme, GetFenceData(), out FxEffectSettings selectedFx))
                    SetFxConfiguration(selectedFx);
                else
                {
                    FxEffectSettings disabled = FxConfiguration.Copy();
                    disabled.Enabled = false;
                    SetFxConfiguration(disabled);
                }
            }

            if (FxConfiguration.RecipeId.Length == 0 &&
                FxLegacyThemeMigration.TryCreateSettings(AnimationTheme, GetFenceData(), out FxEffectSettings recoveredFx))
                SetFxConfiguration(recoveredFx);

            // A recipe-backed configuration owns the panel's effect path. Do not also start the
            // legacy ParticleOverlay / DispatcherTimer renderer for the same persisted theme.
            bool themeHasRecipe = FxLegacyThemeMigration.TryGetRecipeId(AnimationTheme, out string themeRecipeId);
            bool configOwnsTheme = themeHasRecipe && string.Equals(FxConfiguration.RecipeId, themeRecipeId, StringComparison.Ordinal);
            if (FxConfiguration.Enabled || configOwnsTheme || FxConfiguration.RecipeId.Length > 0)
            {
                if (IsLoaded)
                    (Application.Current as App)?.FxPanelEffects?.RegisterFence(this, PanelFxVisual, FxConfiguration);
                return;
            }

            if (AnimationTheme == "none") return;

            // Modo Gaming / Ahorro: la animación elegida se recuerda pero no se arranca (ni sus temporizadores).
            if (!PerformanceState.Current.Animations)
            {
                _animPausedByPlan = true;
                Logger.Info($"Animación «{AnimationTheme}» en pausa: perfil de rendimiento {PerformanceState.Current.Profile}.");
                return;
            }
            _animPausedByPlan = false;

            // Try to load from Mods folder first
            string modsDir = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(
                    System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName)!,
                "Mods");
            string modFile = System.IO.Path.Combine(modsDir, AnimationTheme + ".kuid");
            if (ModsFeature.Enabled && System.IO.File.Exists(modFile))
            {
                LoadModAnimation(modFile);
                return;
            }

            // Built-in animation
            StartBuiltinAnimation(AnimationTheme);
        }

        private void StopAnimation()
        {
            _animTimer?.Stop();
            _animTimer = null;
            if (_animCanvas != null && MainBorder.Child is System.Windows.Controls.Grid g)
            {
                // Remove overlay canvas if it was added
                if (g.Children.Contains(_animCanvas))
                    g.Children.Remove(_animCanvas);
            }
            _animCanvas = null;

            PreviewMouseLeftButtonDown -= FxPointerButton;
            PreviewMouseLeftButtonUp   -= FxPointerButton;
            if (_fxOverlay != null)
            {
                _fxOverlay.Stop();
                if (_fxOverlay is UIElement fxEl && MainBorder.Child is System.Windows.Controls.Grid fxHost)
                    fxHost.Children.Remove(fxEl);
                _fxOverlay = null;
                UpdateGlowEffect();
            }

            MainBorder.Effect = null;
        }

        private void StartBuiltinAnimation(string theme)
        {
            // Motor de recetas (fxr-*): efectos declarativos con capas, ratón y efectos de superficie.
            if (FxLibrary.IsRecipeTheme(theme))
            {
                if (FxLibrary.TryResolve(theme, ModsFolderPath, out FxRecipe fxr)) StartRecipe(fxr);
                else Logger.Warn($"Efecto «{theme}» no encontrado en el catálogo ni en la carpeta Mods.");
                return;
            }

            // Temas de partículas (fx-*): una sola capa de dibujo con un único temporizador.
            if (AnimationThemes.TryGetKind(theme, out ParticleKind fxKind))
            {
                StartParticleTheme(fxKind, null, 1.0, 1.0);
                return;
            }

            // All built-in animations use WPF effects / dispatcher timers
            switch (theme)
            {
                case "pulse":   AnimatePulse();   break;
                case "glow":    AnimateGlow();    break;
                case "electric":AnimateElectric();break;
                case "matrix":  AnimateMatrix();  break;
                case "fire":    AnimateFire();    break;
                case "aurora":  AnimateAurora();  break;
                case "rain":    AnimateRain();    break;
                case "stars":   AnimateStars();   break;
            }
        }

        // ── Pulse ─────────────────────────────────────────────────────────────
        private void AnimatePulse()
        {
            var anim = new System.Windows.Media.Animation.DoubleAnimation
            {
                From = 1.0, To = 0.75, Duration = TimeSpan.FromSeconds(1.6),
                AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
                EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut }
            };
            BeginAnimation(OpacityProperty, anim);
        }

        // ── Neon Glow ─────────────────────────────────────────────────────────
        private void AnimateGlow()
        {
            var blur = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(0x5B, 0x9C, 0xF6),
                BlurRadius = 18, ShadowDepth = 0, Opacity = 0.85
            };
            MainBorder.Effect = blur;

            double t = 0;
            _animTimer = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(50) };
            _animTimer.Tick += (_, _) =>
            {
                t += 0.08;
                blur.BlurRadius = 12 + 12 * Math.Sin(t);
                blur.Opacity    = 0.55 + 0.45 * Math.Sin(t * 0.7);
            };
            _animTimer.Start();
        }

        // ── Electric ─────────────────────────────────────────────────────────
        private void AnimateElectric()
        {
            var blur = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0x00),
                BlurRadius = 8, ShadowDepth = 0, Opacity = 0.9
            };
            MainBorder.Effect = blur;
            var rng = new Random();
            _animTimer = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(80) };
            _animTimer.Tick += (_, _) =>
            {
                blur.BlurRadius = rng.Next(4, 28);
                blur.Opacity    = 0.4 + rng.NextDouble() * 0.6;
                byte r = (byte)rng.Next(180, 255);
                byte g = (byte)rng.Next(180, 255);
                blur.Color = System.Windows.Media.Color.FromRgb(r, g, 0);
            };
            _animTimer.Start();
        }

        // ── Matrix ─────────────────────────────────────────────────────────
        private void AnimateMatrix()
        {
            var blur = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(0x00, 0xFF, 0x41),
                BlurRadius = 14, ShadowDepth = 0, Opacity = 0.7
            };
            MainBorder.Effect = blur;
            double t = 0;
            _animTimer = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(100) };
            _animTimer.Tick += (_, _) =>
            {
                t += 0.15;
                blur.BlurRadius = 8 + 10 * Math.Abs(Math.Sin(t));
                blur.Opacity = 0.3 + 0.7 * Math.Abs(Math.Sin(t * 1.3));
            };
            _animTimer.Start();
        }

        // ── Fire ─────────────────────────────────────────────────────────────
        private void AnimateFire()
        {
            var blur = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(0xFF, 0x60, 0x00),
                BlurRadius = 20, ShadowDepth = 0, Opacity = 0.8
            };
            MainBorder.Effect = blur;
            var rng = new Random();
            double t = 0;
            _animTimer = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(60) };
            _animTimer.Tick += (_, _) =>
            {
                t += 0.12;
                int red   = 200 + rng.Next(55);
                int green = (int)(60 + 60 * Math.Abs(Math.Sin(t)));
                blur.Color = System.Windows.Media.Color.FromRgb((byte)red, (byte)green, 0);
                blur.BlurRadius = 14 + rng.Next(14);
                blur.Opacity = 0.6 + rng.NextDouble() * 0.4;
            };
            _animTimer.Start();
        }

        // ── Aurora ────────────────────────────────────────────────────────────
        private void AnimateAurora()
        {
            var blur = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(0x00, 0xFF, 0xC8),
                BlurRadius = 22, ShadowDepth = 0, Opacity = 0.7
            };
            MainBorder.Effect = blur;
            double t = 0;
            _animTimer = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(70) };
            _animTimer.Tick += (_, _) =>
            {
                t += 0.04;
                byte r = (byte)(60  + 80  * Math.Abs(Math.Sin(t * 0.7)));
                byte g = (byte)(180 + 75  * Math.Sin(t));
                byte b = (byte)(160 + 95  * Math.Cos(t * 1.3));
                blur.Color = System.Windows.Media.Color.FromRgb(r, g, b);
                blur.BlurRadius = 18 + 12 * Math.Sin(t * 0.5);
                blur.Opacity = 0.5 + 0.4 * Math.Sin(t * 0.9);
            };
            _animTimer.Start();
        }

        // ── Rain ─────────────────────────────────────────────────────────────
        private void AnimateRain()
        {
            var blur = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(0x60, 0xA0, 0xFF),
                BlurRadius = 10, ShadowDepth = 0, Opacity = 0.6
            };
            MainBorder.Effect = blur;
            double t = 0;
            _animTimer = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(55) };
            _animTimer.Tick += (_, _) =>
            {
                t += 0.18;
                blur.BlurRadius = 6 + 10 * Math.Abs(Math.Sin(t * 2.1));
                blur.Opacity = 0.35 + 0.45 * Math.Abs(Math.Cos(t));
                byte blue = (byte)(160 + 95 * Math.Abs(Math.Sin(t * 0.8)));
                blur.Color = System.Windows.Media.Color.FromRgb(80, 140, blue);
            };
            _animTimer.Start();
        }

        // ── Stars ─────────────────────────────────────────────────────────────
        private void AnimateStars()
        {
            var blur = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0xE0),
                BlurRadius = 16, ShadowDepth = 0, Opacity = 0.6
            };
            MainBorder.Effect = blur;
            double t = 0;
            _animTimer = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(90) };
            _animTimer.Tick += (_, _) =>
            {
                t += 0.06;
                blur.BlurRadius = 10 + 14 * Math.Abs(Math.Sin(t * 0.4));
                blur.Opacity = 0.2 + 0.7 * Math.Pow(Math.Abs(Math.Sin(t)), 3);
                byte v = (byte)(200 + 55 * Math.Abs(Math.Sin(t * 1.7)));
                blur.Color = System.Windows.Media.Color.FromRgb(v, v, (byte)(v - 20));
            };
            _animTimer.Start();
        }

        // ── Temas de partículas (fx-*) ─────────────────────────────────────────
        private IFxLayer? _fxOverlay;
        private ParticleKind _fxKind;
        private string? _fxBaseColor;
        private double _fxBaseSpeed = 1.0, _fxBaseDensity = 1.0;

        /// <summary>Carpeta donde viven los mods .kuid (junto al ejecutable).</summary>
        public static string ModsFolderPath =>
            System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName)!,
                "Mods");

        private void StartParticleTheme(ParticleKind kind, string? themeColor, double themeSpeed, double themeDensity)
        {
            if (MainBorder.Child is not System.Windows.Controls.Grid host)
            {
                Logger.Warn("Tema de partículas: el panel no tiene el contenedor esperado.");
                return;
            }

            _fxKind        = kind;
            _fxBaseColor   = themeColor;
            _fxBaseSpeed   = themeSpeed;
            _fxBaseDensity = themeDensity;

            FxThrottle.ApplyFpsCap(FenceManager.Instance.Settings.AnimationFpsCap);
            var overlay = new ParticleOverlay(kind) { IsHitTestVisible = false };
            overlay.Configure(ResolveFxColor(), ResolveFxSpeed(), ResolveFxDensity(), AnimationBrightness, AnimationSize, AnimationWind, AnimationLayerColors);
            overlay.SetEnergySaver(FenceManager.Instance.Settings.AnimationIdleSleep);
            overlay.Suspend(_restInvisible);   // si el panel está invisible (Fantasma al 0 %), nace en pausa
            // La aurora va DETRÁS de los iconos y el título (es un fondo); el resto de efectos, por encima.
            if (kind == ParticleKind.Aurora) host.Children.Insert(0, overlay);
            else host.Children.Add(overlay);
            _fxOverlay = overlay;
            UpdateGlowEffect();   // sin brillo exterior mientras haya partículas
            Logger.Info($"Animación: partículas {kind} iniciadas (tema «{AnimationTheme}»).");
        }

        /// <summary>Reaplica color / velocidad / densidad del panel sobre la animación en marcha (sin reiniciarla).</summary>
        public void UpdateAnimationTuning()
        {
            if (FxConfiguration.Enabled && FxLegacyThemeMigration.TryCreateSettings(AnimationTheme, GetFenceData(), out FxEffectSettings migrated))
            {
                SetFxConfiguration(migrated);
                return;
            }
            if (_fxOverlay is ParticleOverlay po)
                po.Configure(ResolveFxColor(), ResolveFxSpeed(), ResolveFxDensity(), AnimationBrightness, AnimationSize, AnimationWind, AnimationLayerColors);
            else if (_fxOverlay is FxOverlay fo)
                fo.Configure(ResolveFxOverrideColors(), ResolveFxSpeed(), ResolveFxDensity(), AnimationBrightness, AnimationSize, AnimationWind);
        }

        // ── Motor de recetas ───────────────────────────────────────────────
        private void StartRecipe(FxRecipe recipe)
        {
            if (MainBorder.Child is not System.Windows.Controls.Grid host)
            {
                Logger.Warn("Efecto: el panel no tiene el contenedor esperado.");
                return;
            }

            _fxBaseColor   = null;
            _fxBaseSpeed   = 1.0;
            _fxBaseDensity = 1.0;

            FxThrottle.ApplyFpsCap(FenceManager.Instance.Settings.AnimationFpsCap);
            var overlay = new FxOverlay(recipe) { IsHitTestVisible = false };
            overlay.Configure(ResolveFxOverrideColors(), ResolveFxSpeed(), ResolveFxDensity(), AnimationBrightness, AnimationSize, AnimationWind);
            overlay.SetEnergySaver(FenceManager.Instance.Settings.AnimationIdleSleep);
            overlay.Suspend(_restInvisible);
            if (overlay.BehindIcons) host.Children.Insert(0, overlay);
            else host.Children.Add(overlay);
            _fxOverlay = overlay;

            PreviewMouseLeftButtonDown += FxPointerButton;
            PreviewMouseLeftButtonUp   += FxPointerButton;
            UpdateGlowEffect();
            Logger.Info($"Animación: efecto «{recipe.Id}» iniciado (tema «{AnimationTheme}»).");
        }

        private void FxPointerButton(object sender, MouseButtonEventArgs e) =>
            (_fxOverlay as FxOverlay)?.OnPointerButton(e);

        /// <summary>Lista de colores que el usuario fuerza sobre un efecto del motor nuevo; vacío = los colores propios del efecto.</summary>
        private string ResolveFxOverrideColors()
        {
            string list = AnimationThemes.NormalizeColorList(AnimationLayerColors);
            return list.Length > 0 ? list : AnimationThemes.NormalizeColor(AnimationColor);
        }

        // Prioridad del color: el del panel → el del tema/mod → el predeterminado del tipo.
        private System.Windows.Media.Color ResolveFxColor()
        {
            string hex = AnimationThemes.NormalizeColor(AnimationColor);
            if (hex.Length == 0) hex = AnimationThemes.NormalizeColor(_fxBaseColor);
            if (hex.Length == 0) hex = AnimationThemes.DefaultColor(_fxKind);
            return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        }

        private double ResolveFxSpeed()   => AnimationThemes.ClampSpeed(_fxBaseSpeed * AnimationSpeed);
        private double ResolveFxDensity() => AnimationThemes.ClampDensity(_fxBaseDensity * AnimationDensity);

        // ── Mod loader (reads .kuid text files from Mods/ folder) ─────────────
        private void LoadModAnimation(string filePath)
        {
            // .kuid mod format is JSON with animation parameters
            try
            {
                var json = System.IO.File.ReadAllText(filePath);

                // Efecto con capas (receta del motor nuevo): mismo archivo .kuid, formato ampliado.
                if (FxRecipe.LooksLikeRecipe(json))
                {
                    if (FxRecipe.TryParse(json, out FxRecipe modRecipe, out string recipeError)) StartRecipe(modRecipe);
                    else Logger.Warn($"Efecto «{System.IO.Path.GetFileName(filePath)}» no válido: {recipeError}");
                    return;
                }

                var mod  = Newtonsoft.Json.JsonConvert.DeserializeObject<KuidMod>(json);
                if (mod == null) return;

                // Mod de partículas: «Type» elige el tema; Color / ParticleSpeed / ParticleDensity lo personalizan.
                if (!string.IsNullOrWhiteSpace(mod.Type))
                {
                    if (AnimationThemes.TryParseTypeName(mod.Type, out ParticleKind modKind))
                        StartParticleTheme(modKind, mod.Color, mod.ParticleSpeed, mod.ParticleDensity);
                    else
                        Logger.Warn($"Mod de animación: tipo desconocido «{mod.Type}». Válidos: rain, snow, embers, starfield, aurora, fireflies, bubbles, meteors, petals, bokeh, fog.");
                    return;
                }

                var blur = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter
                              .ConvertFromString(mod.GlowColor ?? "#5B9CF6"),
                    BlurRadius = mod.BlurMin, ShadowDepth = 0, Opacity = mod.OpacityMin
                };
                MainBorder.Effect = blur;

                double t = 0;
                _animTimer = new System.Windows.Threading.DispatcherTimer
                    { Interval = TimeSpan.FromMilliseconds(Math.Max(16, mod.FrameMs)) };
                _animTimer.Tick += (_, _) =>
                {
                    t += mod.Speed;
                    blur.BlurRadius = mod.BlurMin + (mod.BlurMax - mod.BlurMin)
                                      * (0.5 + 0.5 * Math.Sin(t));
                    blur.Opacity    = mod.OpacityMin + (mod.OpacityMax - mod.OpacityMin)
                                      * (0.5 + 0.5 * Math.Sin(t * mod.OpacitySpeed));
                };
                _animTimer.Start();
            }
            catch (System.Exception err) { Logger.Warn("Animación de borde: parámetros inválidos", err); }
        }

        private class KuidMod
        {
            public string? GlowColor   { get; set; } = "#5B9CF6";
            public double  BlurMin     { get; set; } = 8;
            public double  BlurMax     { get; set; } = 24;
            public double  OpacityMin  { get; set; } = 0.4;
            public double  OpacityMax  { get; set; } = 0.9;
            public double  OpacitySpeed{ get; set; } = 0.7;
            public double  Speed       { get; set; } = 0.08;
            public int     FrameMs     { get; set; } = 50;

            // Mods de partículas (opcionales; si «Type» está vacío se usa el brillo de borde de arriba)
            public string? Type            { get; set; }
            public string? Color           { get; set; }
            public double  ParticleSpeed   { get; set; } = 1.0;
            public double  ParticleDensity { get; set; } = 1.0;
        }

        public void ApplyButtonVisibility(bool lockBtn, bool pinBtn, bool collapseBtn, bool settingsBtn, bool deleteBtn)
        {
            _titleButtonPrefs = new TitleButtons(lockBtn, pinBtn, collapseBtn, settingsBtn, deleteBtn);
            RefreshTitleButtons();
        }

        // FIX 3: Store the user-defined expanded height instead of using a constant
        private double _expandedHeight = 320;

        public FenceMode Mode { get; set; } = FenceMode.Static;
        public IconSize IconSize { get; set; } = IconSize.Medium;
        public string FenceTitle { get; set; } = "Nuevo Fence";
        public bool ShowTitle { get; set; } = true;
        public string AnimationTheme { get; set; } = "none";
        public string AnimationColor   { get; set; } = "";    // "" = color propio del tema
        public double AnimationSpeed   { get; set; } = 1.0;
        public double AnimationDensity { get; set; } = 1.0;
        public double AnimationBrightness { get; set; } = 1.0;
        public string AnimationLayerColors { get; set; } = "";
        public double AnimationSize    { get; set; } = 1.0;
        public double AnimationWind    { get; set; } = 0.0;
        public ObservableCollection<FenceShortcut> Shortcuts { get; } = new();

        public event EventHandler<FencePanel>? PanelDeleted;
    }
}
