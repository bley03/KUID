using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KUID.Services.Fx
{
    /// <summary>
    /// Catálogo de efectos del motor nuevo (ids «fxr-…») y carga de efectos propios (<c>.kuidfx</c>).
    /// Cada efecto es una <see cref="FxRecipe"/>: se puede copiar, editar y compartir como un archivo JSON.
    /// LÓGICA PURA (sin WPF).
    /// </summary>
    public static class FxLibrary
    {
        public const string ThemePrefix = "fxr-";
        public const string UserFileExtension = ".kuidfx";

        /// <summary>Datos para mostrar un efecto en la interfaz (tarjeta y lista).</summary>
        public sealed record Entry(string Id, string Emoji, string Name, string Description, string Bg, string Accent);

        private static readonly Dictionary<string, FxRecipe> Recipes = new(StringComparer.Ordinal);
        private static readonly List<Entry> EntryList = new();

        public static IReadOnlyList<Entry> Entries => EntryList;

        /// <summary>
        /// Colores propios de una receta (paleta, capas y superficies), normalizados («#RRGGBB»), sin repetidos y en orden.
        /// Sirve para mostrar qué colores usa un efecto en «Auto» y como punto de partida al editar sus capas de color.
        /// </summary>
        public static List<string> PaletteOf(FxRecipe recipe)
        {
            var palette = new List<string>();
            void Add(string? color)
            {
                string n = FxValueRules.NormalizeColor(color);
                if (n.Length > 0 && !palette.Contains(n)) palette.Add(n);
            }
            if (recipe == null) return palette;
            foreach (string c in recipe.Colors ?? new List<string>()) Add(c);
            foreach (FxLayer layer in recipe.Layers ?? new List<FxLayer>())
                foreach (string c in layer.Colors ?? new List<string>()) Add(c);
            foreach (FxSurface surface in recipe.Surfaces ?? new List<FxSurface>()) Add(surface.Color);
            return palette;
        }

        /// <summary>
        /// Efectos que el usuario puede elegir en Temas: los básicos y los de la tienda que tenga instalados.
        /// <see cref="Entries"/> sigue teniéndolos todos (los paneles resuelven cualquier receta por su id).
        /// </summary>
        public static IReadOnlyList<Entry> AvailableEntries(StoreState? state = null)
        {
            StoreState s = state ?? StoreState.Default;
            return EntryList.Where(e => StoreCatalog.IsThemeAvailable(ThemePrefix + e.Id, s)).ToList();
        }

        static FxLibrary()
        {
            // ── 1. Constelación: puntos que se unen con líneas y se acercan al cursor ─────────────
            Add("constelacion", "✦", "Constelación", "Estrellas que se unen con hilos de luz y siguen tu cursor.", "#0B1230", "#7C8CFF",
                new FxRecipe
                {
                    Colors = { "#9FD0FF", "#C4B5FD" }, Warmup = 5,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Dot, Halo = true, SizeMin = 1.6, SizeMax = 3.2,
                            Rate = 9, Max = 36, LifeMin = 14, LifeMax = 26, SpeedMin = 5, SpeedMax = 15,
                            AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.6, AlphaMax = 1,
                            Wrap = true, LinkDistance = 88, LinkAlpha = 0.55,
                            Attract = 70, CursorRadius = 150, WindResponse = 0.4
                        }
                    }
                });

            // ── 2. Enjambre: partículas con estela que orbitan el cursor ──────────────────────────
            Add("enjambre", "🐝", "Enjambre", "Un enjambre de luces con estela que revolotea y se pega a tu cursor.", "#1F1405", "#FFB020",
                new FxRecipe
                {
                    Colors = { "#FFD166", "#FF9F1C", "#FFEFB5" }, Fps = 60, Warmup = 4,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Dot, SizeMin = 1.4, SizeMax = 2.6, Trail = 7, LineWidth = 1.3,
                            Rate = 40, Max = 64, LifeMin = 6, LifeMax = 11, SpeedMin = 20, SpeedMax = 55,
                            Turbulence = 130, TurbulenceScale = 0.010, Swirl = 18, Drag = 0.7,
                            AlphaCurve = FxAlphaCurve.FadeInOut, Wrap = true,
                            Attract = 560, CursorRadius = 170, HoverBoost = 1.4
                        }
                    }
                });

            // ── 3. Sonar: ecos distribuidos por el panel y ondas desde el puntero ─────────────────
            Add("sonar", "◎", "Sonar", "Ecos de radar que aparecen por el panel; cada clic lanza su propia onda.", "#04201A", "#34D399",
                new FxRecipe
                {
                    Colors = { "#34D399", "#6EE7B7" }, Warmup = 3,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Ring, Region = FxRegion.Area, LineWidth = 1.4,
                            SizeMin = 30, SizeMax = 82, SizeCurve = FxSizeCurve.Grow, AlphaCurve = FxAlphaCurve.FadeOut,
                            Rate = 1.05, Max = 12, LifeMin = 2.2, LifeMax = 3.6, SpeedMin = 0, SpeedMax = 0,
                            AlphaMin = 0.48, AlphaMax = 0.82
                        },
                        new FxLayer
                        {
                            Shape = FxShape.Ring, Region = FxRegion.Cursor, LineWidth = 1.2,
                            SizeMin = 26, SizeMax = 48, SizeCurve = FxSizeCurve.Grow, AlphaCurve = FxAlphaCurve.FadeOut,
                            Rate = 1.6, Max = 8, LifeMin = 1.5, LifeMax = 2.4, SpeedMin = 0, SpeedMax = 0, BurstOnClick = 2
                        },
                        new FxLayer
                        {
                            Shape = FxShape.Dot, Halo = true, SizeMin = 2, SizeMax = 3.4,
                            Rate = 0.9, Max = 6, LifeMin = 3, LifeMax = 5, SpeedMin = 0, SpeedMax = 0,
                            AlphaCurve = FxAlphaCurve.FadeInOut
                        }
                    }
                });

            // ── 4. Seda de energía: cintas que fluyen y esquivan el cursor ────────────────────────
            Add("seda", "🎗", "Seda de energía", "Cintas de luz que fluyen como seda y se apartan de tu cursor.", "#1A0B2B", "#F472B6",
                new FxRecipe
                {
                    Colors = { "#F472B6", "#A78BFA", "#38BDF8" }, Fps = 60, Warmup = 6,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Dot, Region = FxRegion.Left, Angle = 0, Spread = 50,
                            SizeMin = 1.5, SizeMax = 2.4, Trail = 14, LineWidth = 1.8,
                            Rate = 5, Max = 18, LifeMin = 6, LifeMax = 10, SpeedMin = 30, SpeedMax = 62,
                            Turbulence = 95, TurbulenceScale = 0.008, Drag = 0.2, AlphaCurve = FxAlphaCurve.FadeInOut,
                            Attract = -320, CursorRadius = 110
                        }
                    }
                });

            // ── 5. Chispas de soldadura: saltan desde el marco, con gravedad ──────────────────────
            Add("chispas", "⚡", "Chispas", "Chispas que saltan del marco hacia dentro; los clics sueltan una ráfaga.", "#1C0E05", "#FF9A2E",
                new FxRecipe
                {
                    Colors = { "#FFB020", "#FFE08A", "#FF6B2C" }, Fps = 60, Warmup = 2,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Streak, Region = FxRegion.Edges, Inward = true, Spread = 70,
                            SizeMin = 3, SizeMax = 7, LineWidth = 1.5,
                            Rate = 11, Max = 44, LifeMin = 0.5, LifeMax = 1.1, SpeedMin = 90, SpeedMax = 210,
                            Gravity = 170, Drag = 1.1, AlphaCurve = FxAlphaCurve.FadeOut, BurstOnClick = 16
                        },
                        new FxLayer
                        {
                            Shape = FxShape.Glow, Region = FxRegion.Edges,
                            SizeMin = 12, SizeMax = 24, AlphaMin = 0.35, AlphaMax = 0.6, AlphaCurve = FxAlphaCurve.FadeOut,
                            Rate = 2.2, Max = 8, LifeMin = 0.4, LifeMax = 0.8, SpeedMin = 0, SpeedMax = 0
                        }
                    }
                });

            // ── 6. Código: glifos que caen y cambian, huyen del cursor ────────────────────────────
            Add("codigo", "⌨", "Código", "Lluvia de símbolos que mutan al caer. Se apartan de tu cursor.", "#021A10", "#00FF9C",
                new FxRecipe
                {
                    Colors = { "#00FF9C", "#7CFFCB", "#19D68A" }, Warmup = 4,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Glyph, Region = FxRegion.Top, Angle = 90, Spread = 8,
                            Glyphs = "01ABCDEF{}[]<>/#$%=+*",
                            SizeMin = 9, SizeMax = 14, Rate = 22, Max = 72, LifeMin = 3, LifeMax = 6,
                            SpeedMin = 50, SpeedMax = 115, AlphaCurve = FxAlphaCurve.FadeInOut, AlphaMin = 0.5, AlphaMax = 1,
                            Attract = -260, CursorRadius = 90
                        }
                    }
                });

            // ── 7. Vórtice: agujero negro; todo espirala hacia el centro ──────────────────────────
            Add("vortice", "🌀", "Vórtice", "Un agujero negro en miniatura: la luz espirala hacia el centro.", "#12062B", "#C084FC",
                new FxRecipe
                {
                    Colors = { "#C084FC", "#60A5FA", "#F0ABFC" }, Warmup = 5,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Dot, Region = FxRegion.Edges, Inward = true, Spread = 10,
                            SizeMin = 1.4, SizeMax = 2.6, Trail = 9, LineWidth = 1.3,
                            Rate = 14, Max = 60, LifeMin = 5, LifeMax = 8, SpeedMin = 14, SpeedMax = 30,
                            Swirl = 150, CenterPull = 26, Drag = 0.25, AlphaCurve = FxAlphaCurve.FadeInOut
                        },
                        new FxLayer
                        {
                            Shape = FxShape.Glow, Region = FxRegion.Center, SizeMin = 46, SizeMax = 64,
                            SizeCurve = FxSizeCurve.Pulse, AlphaCurve = FxAlphaCurve.Pulse, AlphaMin = 0.22, AlphaMax = 0.32,
                            Rate = 0.5, Max = 2, LifeMin = 5, LifeMax = 7, SpeedMin = 0, SpeedMax = 0
                        }
                    }
                });

            // ── 8. Cristales: facetas que caen girando, con un destello que cruza ─────────────────
            Add("cristales", "💎", "Cristales", "Facetas de cristal que giran despacio y un destello de luz que las cruza.", "#0A1730", "#7DD3FC",
                new FxRecipe
                {
                    Colors = { "#7DD3FC", "#A5B4FC", "#F5D0FE" }, Warmup = 8,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Poly, Sides = 6, Region = FxRegion.Top, Angle = 90, Spread = 30,
                            SizeMin = 6, SizeMax = 15, Spin = 38, AlphaMin = 0.22, AlphaMax = 0.55, AlphaCurve = FxAlphaCurve.FadeInOut,
                            Rate = 2.6, Max = 22, LifeMin = 9, LifeMax = 15, SpeedMin = 8, SpeedMax = 20, Turbulence = 10
                        },
                        new FxLayer
                        {
                            Shape = FxShape.Poly, Sides = 3, Region = FxRegion.Top, Angle = 90, Spread = 40,
                            SizeMin = 3, SizeMax = 7, Spin = 70, AlphaMin = 0.3, AlphaMax = 0.7, AlphaCurve = FxAlphaCurve.FadeInOut,
                            Rate = 3, Max = 24, LifeMin = 7, LifeMax = 12, SpeedMin = 12, SpeedMax = 28
                        }
                    },
                    Surfaces = { new FxSurface { Kind = FxSurfaceKind.Sweep, Color = "#FFFFFF", Alpha = 0.16, Speed = 0.7 } }
                });

            // ── 9. Confeti: colorido, cae con gravedad y estalla donde haces clic ─────────────────
            Add("confeti", "🎉", "Confeti", "Confeti multicolor; haz clic en el panel y estalla una ráfaga.", "#1B0F2E", "#FF5E78",
                new FxRecipe
                {
                    Colors = { "#FF5E78", "#FFD166", "#06D6A0", "#4CC9F0", "#B388FF" }, Fps = 60, Warmup = 4,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Poly, Sides = 4, Region = FxRegion.Top, Angle = 90, Spread = 80,
                            SizeMin = 2.6, SizeMax = 5.2, Spin = 340, AlphaMin = 0.8, AlphaMax = 1, AlphaCurve = FxAlphaCurve.FadeOut,
                            Rate = 13, Max = 64, LifeMin = 4, LifeMax = 7, SpeedMin = 20, SpeedMax = 70,
                            Gravity = 85, Drag = 0.5, Turbulence = 30, BurstOnClick = 26
                        }
                    }
                });

            // ── 10. Polvo de estrellas: el cursor deja un rastro de destellos ─────────────────────
            Add("polvo", "✨", "Polvo de estrellas", "Tu cursor deja un rastro de destellos que se apagan. Fondo de estrellas tenues.", "#0E0B24", "#FDE68A",
                new FxRecipe
                {
                    Colors = { "#FDE68A", "#FCA5A5", "#C4B5FD" }, Fps = 60, Warmup = 3,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Spark, Region = FxRegion.Cursor, SizeMin = 3, SizeMax = 6.5, Spin = 120,
                            Rate = 42, Max = 60, LifeMin = 0.8, LifeMax = 1.7, SpeedMin = 10, SpeedMax = 60,
                            Gravity = 28, Drag = 1.0, AlphaCurve = FxAlphaCurve.FadeOut, BurstOnClick = 14
                        },
                        new FxLayer
                        {
                            Shape = FxShape.Dot, SizeMin = 0.9, SizeMax = 1.9, AlphaMin = 0.4, AlphaMax = 0.95,
                            AlphaCurve = FxAlphaCurve.Flicker, Rate = 3.2, Max = 20, LifeMin = 3, LifeMax = 6,
                            SpeedMin = 0, SpeedMax = 0
                        }
                    }
                });

            // ── 11. Cometa en el marco: dos luces persiguiéndose por el borde ─────────────────────
            Add("cometa_marco", "☄", "Cometa en el marco", "Dos cometas de luz recorren el borde del panel, una persiguiendo a la otra.", "#06182B", "#38BDF8",
                new FxRecipe
                {
                    Colors = { "#38BDF8", "#F472B6" }, Warmup = 0,
                    Surfaces =
                    {
                        new FxSurface { Kind = FxSurfaceKind.FrameComet, Color = "#38BDF8", Speed = 0.8, Alpha = 0.95, Width = 2.2 },
                        new FxSurface { Kind = FxSurfaceKind.FrameComet, Color = "#F472B6", Speed = 0.57, Alpha = 0.9, Width = 2.2 },
                        new FxSurface { Kind = FxSurfaceKind.Breath, Color = "#38BDF8", Speed = 0.6, Alpha = 0.16, Width = 3 }
                    }
                });

            // ── 12. Bioluminiscencia: plancton que brilla más cuando lo molestas ──────────────────
            Add("bioluz", "🌊", "Bioluminiscencia", "Plancton luminoso que flota; brilla más y se aparta cuando lo rozas.", "#031A24", "#22D3EE",
                new FxRecipe
                {
                    Colors = { "#22D3EE", "#2DD4BF", "#38BDF8" }, Warmup = 7, BehindIcons = true,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Glow, SizeMin = 12, SizeMax = 28, SizeCurve = FxSizeCurve.Pulse,
                            AlphaMin = 0.14, AlphaMax = 0.34, AlphaCurve = FxAlphaCurve.Pulse,
                            Rate = 5, Max = 26, LifeMin = 6, LifeMax = 10, SpeedMin = 4, SpeedMax = 12,
                            Turbulence = 24, TurbulenceScale = 0.01, Wrap = true, Attract = -150, CursorRadius = 100,
                            HoverBoost = 2.6, BurstOnClick = 8
                        },
                        new FxLayer
                        {
                            Shape = FxShape.Dot, Halo = true, SizeMin = 1.2, SizeMax = 2.4,
                            AlphaMin = 0.5, AlphaMax = 1, AlphaCurve = FxAlphaCurve.Flicker,
                            Rate = 8, Max = 34, LifeMin = 4, LifeMax = 8, SpeedMin = 5, SpeedMax = 16,
                            Turbulence = 30, Wrap = true, Attract = -120, CursorRadius = 90
                        }
                    }
                });

            // ── 13. Datos en tránsito: pulsos que viajan por «cables» horizontales y verticales ──
            Add("datos", "🔌", "Datos en tránsito", "Pulsos de luz que cruzan el panel en línea recta, como tráfico por un circuito.", "#06101F", "#22D3EE",
                new FxRecipe
                {
                    Colors = { "#22D3EE", "#E879F9", "#A3E635" }, Fps = 60, Warmup = 4,
                    Layers =
                    {
                        new FxLayer
                        {
                            Shape = FxShape.Dot, Region = FxRegion.Left, Angle = 0, Spread = 0,
                            SizeMin = 1.6, SizeMax = 2.6, Trail = 10, LineWidth = 1.6,
                            Rate = 2.6, Max = 14, LifeMin = 3, LifeMax = 6, SpeedMin = 90, SpeedMax = 190,
                            AlphaCurve = FxAlphaCurve.Constant, AlphaMin = 0.8, AlphaMax = 1
                        },
                        new FxLayer
                        {
                            Shape = FxShape.Dot, Region = FxRegion.Top, Angle = 90, Spread = 0,
                            SizeMin = 1.6, SizeMax = 2.6, Trail = 10, LineWidth = 1.6,
                            Rate = 2.2, Max = 12, LifeMin = 3, LifeMax = 6, SpeedMin = 80, SpeedMax = 170,
                            AlphaCurve = FxAlphaCurve.Constant, AlphaMin = 0.8, AlphaMax = 1
                        }
                    }
                });

            // The same store effect definitions are also available to FX Studio and both FX destinations.
            // StoreCatalog remains authoritative for item IDs, acquisition and installed-file metadata.
            foreach (string legacyTheme in new[] { "pulse", "glow", "electric", "matrix", "fire", "aurora", "rain", "stars" })
            {
                FxRecipe? legacyRecipe = FxLegacyRecipeFactory.CreateBuiltinTheme(legacyTheme);
                if (legacyRecipe != null)
                    Add(legacyRecipe.Id, "✧", legacyRecipe.Name, legacyRecipe.Description, "#101827", legacyRecipe.Colors[0], legacyRecipe);
            }
            foreach (StoreItem item in StoreCatalog.RecipeItems)
            {
                if (FxStoreRecipes.TryGet(item.RecipeId, out FxRecipe storeRecipe))
                    Add(item.Id, "⚡", item.Name, item.Description, "#11182A", item.Color, storeRecipe);
            }
            foreach (StoreItem item in StoreCatalog.Items)
            {
                if (FxLegacyRecipeFactory.TryCreate(item, out FxRecipe legacyRecipe))
                    Add(item.Id, "✦", item.Name, item.Description, "#11182A", item.Color, legacyRecipe);
            }
        }

        private static void Add(string id, string emoji, string name, string desc, string bg, string accent, FxRecipe r)
        {
            r.Id = id; r.Name = name; r.Description = desc;
            r.Sanitize();
            Recipes[id] = r;
            EntryList.Add(new Entry(id, emoji, name, desc, bg, accent));
        }

        /// <summary>«fxr-sonar» → «sonar». Devuelve cadena vacía si no es un tema del motor nuevo.</summary>
        public static string IdFromTheme(string? themeId)
        {
            if (string.IsNullOrWhiteSpace(themeId)) return string.Empty;
            string t = themeId.Trim();
            return t.StartsWith(ThemePrefix, StringComparison.Ordinal) ? t.Substring(ThemePrefix.Length) : string.Empty;
        }

        public static string ThemeIdFor(string recipeId) => ThemePrefix + recipeId;

        public static bool IsRecipeTheme(string? themeId) => IdFromTheme(themeId).Length > 0;

        /// <summary>Receta incluida en la aplicación (copia independiente: editarla no cambia el catálogo).</summary>
        public static bool TryGetBuiltin(string? id, out FxRecipe recipe)
        {
            recipe = new FxRecipe();
            // Legacy store IDs remain resolvable for saved Fence settings, but are not duplicated in FX Studio.
            if (string.Equals(id, "aurora_violeta", StringComparison.Ordinal)) id = "aurora_rosa";
            if (string.IsNullOrWhiteSpace(id) || !Recipes.TryGetValue(id, out var r)) return false;
            return FxRecipe.TryParse(r.ToJson(), out recipe, out _);
        }

        /// <summary>
        /// Resuelve un tema «fxr-…»: primero un efecto propio <c>Mods/&lt;id&gt;.kuidfx</c> (permite sustituir uno incluido),
        /// después el catálogo. <paramref name="modsFolder"/> puede ser null (solo catálogo).
        /// </summary>
        public static bool TryResolve(string? themeId, string? modsFolder, out FxRecipe recipe)
        {
            recipe = new FxRecipe();
            string id = IdFromTheme(themeId);
            if (id.Length == 0 || !IsSafeId(id)) return false;

            if (ModsFeature.Enabled && !string.IsNullOrWhiteSpace(modsFolder))
            {
                try
                {
                    string path = Path.Combine(modsFolder, id + UserFileExtension);
                    if (File.Exists(path) && FxRecipe.TryParse(File.ReadAllText(path), out var user, out _))
                    {
                        if (string.IsNullOrEmpty(user.Id)) user.Id = id;
                        recipe = user;
                        return true;
                    }
                }
                catch { /* archivo ilegible: se usa el del catálogo */ }
            }
            return TryGetBuiltin(id, out recipe);
        }

        /// <summary>Efectos propios instalados en la carpeta Mods (<c>*.kuidfx</c>): id y nombre.</summary>
        public static IReadOnlyList<Entry> ListUserEffects(string? modsFolder)
        {
            var list = new List<Entry>();
            if (!ModsFeature.Enabled || string.IsNullOrWhiteSpace(modsFolder) || !Directory.Exists(modsFolder)) return list;
            try
            {
                foreach (string file in Directory.EnumerateFiles(modsFolder, "*" + UserFileExtension).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    string id = Path.GetFileNameWithoutExtension(file);
                    if (!IsSafeId(id)) continue;
                    if (!FxRecipe.TryParse(File.ReadAllText(file), out var r, out _)) continue;
                    string accent = r.Colors.Count > 0 ? r.Colors[0] : "#FFFFFF";
                    list.Add(new Entry(id, "★", string.IsNullOrWhiteSpace(r.Name) ? id : r.Name, r.Description, "#101827", accent));
                }
            }
            catch { /* carpeta inaccesible */ }
            return list;
        }

        /// <summary>Solo letras, dígitos, «_» y «-»: nunca puede escapar de la carpeta Mods.</summary>
        public static bool IsSafeId(string? id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            foreach (char c in id)
                if (!(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-')) return false;
            return true;
        }
    }
}
