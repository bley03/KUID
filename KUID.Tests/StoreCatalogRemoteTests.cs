using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    public class StoreCatalogRemoteTests
    {
        private const string Url = "https://example.test/store.json";

        private const string Valid = @"{
  ""schema"": 1,
  ""items"": [
    { ""id"": ""uno"",  ""name"": ""Uno"",  ""description"": ""Primero"", ""type"": ""rain"",   ""color"": ""#112233"", ""speed"": 1.5, ""density"": 1.2, ""isNew"": true },
    { ""id"": ""dos"",  ""name"": ""Dos"",  ""type"": ""aurora"" }
  ]
}";

        private static string TempDir() => Path.Combine(Path.GetTempPath(), "kuid_remote_" + Guid.NewGuid().ToString("N"));
        private static void Cleanup(string dir) { try { Directory.Delete(dir, true); } catch { } }

        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
            public int Calls;
            public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) { _respond = respond; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Calls++;
                return Task.FromResult(_respond(request));
            }
        }

        private static HttpResponseMessage Ok(string body) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        // ── Parser ─────────────────────────────────────────────────────────────
        [Fact]
        public void Parse_valid_catalog_reads_items()
        {
            Assert.True(StoreCatalogParser.TryParse(Valid, out var items, out int skipped, out string err), err);
            Assert.Equal(2, items.Count);
            Assert.Equal(0, skipped);
            Assert.Equal("uno", items[0].Id);
            Assert.Equal("#112233", items[0].Color);
            Assert.Equal(1.5, items[0].Speed, 3);
            Assert.True(items[0].IsNew);
            Assert.False(items[1].IsNew);
            Assert.True(items[1].IsFree);
            Assert.Equal(AnimationThemes.DefaultColor(ParticleKind.Aurora), items[1].Color);   // color ausente → el del tipo
        }

        [Fact]
        public void Parse_skips_invalid_items_but_keeps_valid()
        {
            string json = @"{ ""items"": [
                { ""id"": ""../mal"",  ""name"": ""A"", ""type"": ""rain"" },
                { ""id"": ""sin_tipo"", ""name"": ""B"" },
                { ""id"": ""tipo_raro"", ""name"": ""C"", ""type"": ""no_existe"" },
                { ""id"": ""sin_nombre"", ""type"": ""rain"" },
                { ""id"": ""precio_neg"", ""name"": ""D"", ""type"": ""rain"", ""price"": -1 },
                { ""id"": ""velocidad_texto"", ""name"": ""E"", ""type"": ""rain"", ""speed"": ""rapida"" },
                42,
                { ""id"": ""bien"", ""name"": ""Bien"", ""type"": ""snow"" }
            ] }";
            Assert.True(StoreCatalogParser.TryParse(json, out var items, out int skipped, out string err), err);
            Assert.Equal(1, items.Count);
            Assert.Equal("bien", items[0].Id);
            Assert.Equal(7, skipped);
        }

        [Fact]
        public void Parse_normalizes_and_clamps_values()
        {
            string json = @"{ ""items"": [ { ""id"": ""x"", ""name"": ""X"", ""type"": "" FX-Rain "", ""color"": ""f80"", ""speed"": 99, ""density"": 0 } ] }";
            Assert.True(StoreCatalogParser.TryParse(json, out var items, out _, out string err), err);
            var i = items[0];
            Assert.Equal("fx-rain", i.Type);
            Assert.Equal("#FF8800", i.Color);
            Assert.Equal(AnimationThemes.MaxSpeed, i.Speed, 3);
            Assert.True(i.Density >= 0.1);
            // Lo que se escribe en el .kuid solo contiene valores ya validados.
            Assert.True(AnimationThemes.TryParseTypeName(i.Type, out _));
        }

        [Fact]
        public void Parse_rejects_bad_documents()
        {
            string[] bad =
            {
                "", "   ", "esto no es json", "[]", "42",
                @"{ ""schema"": 2, ""items"": [ { ""id"": ""a"", ""name"": ""A"", ""type"": ""rain"" } ] }",
                @"{ ""schema"": ""1"", ""items"": [] }",
                @"{ ""items"": [] }",
                @"{ ""items"": ""no"" }",
                @"{ ""items"": [ { ""id"": ""../x"", ""name"": ""A"", ""type"": ""rain"" } ] }",
                @"{ ""nada"": true }"
            };
            foreach (string json in bad)
                Assert.False(StoreCatalogParser.TryParse(json, out var items, out _, out string err), json);
        }

        [Fact]
        public void Parse_sanitizes_text_and_caps_sizes()
        {
            string longName = new string('N', 100);
            string json = "{ \"items\": [ { \"id\": \"a\", \"name\": \"  Hola\\u0007Mundo\\n \", \"description\": \"" + new string('d', 500) + "\", \"type\": \"rain\" }, " +
                          "{ \"id\": \"b\", \"name\": \"" + longName + "\", \"type\": \"rain\" } ] }";
            Assert.True(StoreCatalogParser.TryParse(json, out var items, out _, out string err), err);
            Assert.Equal("HolaMundo", items[0].Name);
            Assert.Equal(StoreCatalogParser.MaxDescriptionLength, items[0].Description.Length);
            Assert.Equal(StoreCatalogParser.MaxNameLength, items[1].Name.Length);

            var sb = new StringBuilder("{ \"items\": [");
            for (int n = 0; n < 250; n++)
            {
                if (n > 0) sb.Append(',');
                sb.Append("{ \"id\": \"i").Append(n).Append("\", \"name\": \"N").Append(n).Append("\", \"type\": \"snow\" }");
            }
            sb.Append("] }");
            Assert.True(StoreCatalogParser.TryParse(sb.ToString(), out var many, out int skipped, out _));
            Assert.Equal(StoreCatalogParser.MaxItems, many.Count);
            Assert.Equal(50, skipped);
        }

        [Fact]
        public void Parse_duplicate_ids_keep_first_and_bom_is_ignored()
        {
            string json = "\uFEFF" + @"{ ""items"": [
                { ""id"": ""a"", ""name"": ""Primero"", ""type"": ""rain"" },
                { ""id"": ""a"", ""name"": ""Repetido"", ""type"": ""snow"" } ] }";
            Assert.True(StoreCatalogParser.TryParse(json, out var items, out int skipped, out string err), err);
            Assert.Equal(1, items.Count);
            Assert.Equal("Primero", items[0].Name);
            Assert.Equal(1, skipped);
        }

        // ── Servicio ───────────────────────────────────────────────────────────
        [Fact]
        public async Task Load_remote_ok_returns_remote_and_writes_cache()
        {
            string dir = TempDir();
            try
            {
                using var client = new HttpClient(new FakeHandler(_ => Ok(Valid)));
                var r = await StoreCatalogService.LoadAsync(Url, dir, client);
                Assert.Equal(StoreCatalogSource.Remote, r.Source);
                Assert.Equal(2, r.Items.Count);
                Assert.True(File.Exists(Path.Combine(dir, StoreCatalogService.CacheFileName)));
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public async Task Load_offline_uses_cache_then_builtin()
        {
            string dir = TempDir();
            try
            {
                using var offline = new HttpClient(new FakeHandler(_ => throw new HttpRequestException("sin red")));

                // Sin caché: catálogo incluido en la app.
                var first = await StoreCatalogService.LoadAsync(Url, dir, offline);
                Assert.Equal(StoreCatalogSource.BuiltIn, first.Source);
                Assert.Equal(StoreCatalog.Items.Count, first.Items.Count);

                // Con una copia previa buena: se usa esa.
                using var online = new HttpClient(new FakeHandler(_ => Ok(Valid)));
                await StoreCatalogService.LoadAsync(Url, dir, online);
                var second = await StoreCatalogService.LoadAsync(Url, dir, offline);
                Assert.Equal(StoreCatalogSource.Cache, second.Source);
                Assert.Equal("uno", second.Items[0].Id);
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public async Task Load_bad_responses_fall_back_and_never_overwrite_good_cache()
        {
            string dir = TempDir();
            try
            {
                using (var online = new HttpClient(new FakeHandler(_ => Ok(Valid))))
                    await StoreCatalogService.LoadAsync(Url, dir, online);

                Func<HttpRequestMessage, HttpResponseMessage>[] failures =
                {
                    _ => new HttpResponseMessage(HttpStatusCode.NotFound),
                    _ => Ok("<html>no soy json</html>"),
                    _ => Ok(@"{ ""items"": [] }"),
                    _ => Ok(new string('x', StoreCatalogService.MaxBytes + 10)),
                };
                foreach (var failure in failures)
                {
                    using var client = new HttpClient(new FakeHandler(failure));
                    var r = await StoreCatalogService.LoadAsync(Url, dir, client);
                    Assert.Equal(StoreCatalogSource.Cache, r.Source);
                    Assert.Equal("uno", r.Items[0].Id);
                }
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public async Task Load_refuses_non_https_urls_without_touching_the_network()
        {
            string dir = TempDir();
            try
            {
                var handler = new FakeHandler(_ => Ok(Valid));
                using var client = new HttpClient(handler);
                var r = await StoreCatalogService.LoadAsync("http://example.test/store.json", dir, client);
                Assert.Equal(0, handler.Calls);
                Assert.Equal(StoreCatalogSource.BuiltIn, r.Source);

                var r2 = await StoreCatalogService.LoadAsync("file:///C:/x.json", dir, client);
                Assert.Equal(0, handler.Calls);
                Assert.Equal(StoreCatalogSource.BuiltIn, r2.Source);
            }
            finally { Cleanup(dir); }
        }

        [Fact]
        public async Task Load_propagates_cancellation_requested_by_the_caller()
        {
            string dir = TempDir();
            try
            {
                using var client = new HttpClient(new FakeHandler(_ => Ok(Valid)));
                var cts = new CancellationTokenSource();
                cts.Cancel();
                bool cancelled = false;
                try { await StoreCatalogService.LoadAsync(Url, dir, client, cts.Token); }
                catch (OperationCanceledException) { cancelled = true; }
                Assert.True(cancelled);
            }
            finally { Cleanup(dir); }
        }
    }
}
