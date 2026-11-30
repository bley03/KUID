using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class TitleIconSetsTests
    {
        [Theory]
        [InlineData(null, "Fluent")]
        [InlineData("", "Fluent")]
        [InlineData("raro", "Fluent")]
        [InlineData("line", "Line")]
        [InlineData(" NEON ", "Neon")]
        [InlineData("Emoji", "Emoji")]
        public void Norm_devuelve_un_estilo_valido(string? entrada, string esperado)
            => Assert.Equal(esperado, TitleIconSets.Norm(entrada));

        [Fact]
        public void Todos_los_estilos_son_estables_bajo_Norm()
        {
            foreach (var s in TitleIconSets.All)
                Assert.Equal(s, TitleIconSets.Norm(s));
        }
    }
}
