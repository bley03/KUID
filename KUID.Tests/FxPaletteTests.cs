using System.Collections.Generic;
using System.Linq;
using KUID.Services.Fx;
using Xunit;

namespace KUID.Tests
{
    public class FxPaletteTests
    {
        [Fact]
        public void PaletteOf_collects_palette_layers_and_surfaces_without_duplicates_in_order()
        {
            var recipe = new FxRecipe
            {
                Colors = new List<string> { "#ff0000", "00ff00" },
                Layers = new List<FxLayer>
                {
                    new FxLayer { Colors = new List<string> { "#FF0000", "#0000ff" } },
                    new FxLayer()
                },
                Surfaces = new List<FxSurface> { new FxSurface { Color = "#0000FF" }, new FxSurface { Color = "" }, new FxSurface { Color = "#ABC" } }
            };

            Assert.Equal(new[] { "#FF0000", "#00FF00", "#0000FF", "#AABBCC" }, FxLibrary.PaletteOf(recipe));
        }

        [Fact]
        public void PaletteOf_empty_recipe_gives_empty_list()
        {
            Assert.Empty(FxLibrary.PaletteOf(new FxRecipe()));
        }

        [Fact]
        public void PaletteOf_builtin_recipes_only_return_valid_hex_colors()
        {
            foreach (var entry in FxLibrary.Entries)
            {
                Assert.True(FxLibrary.TryGetBuiltin(entry.Id, out FxRecipe recipe), entry.Id);
                Assert.All(FxLibrary.PaletteOf(recipe), c => Assert.Matches("^#[0-9A-F]{6}$", c));
            }
        }
    }
}
