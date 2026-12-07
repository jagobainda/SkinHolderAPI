using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using SkinHolderAPI.Application;
using SkinHolderAPI.Application.Catalog;
using SkinHolderAPI.DataService.Catalog;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.DataService.Items;
using SkinHolderAPI.Tests.Auth;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace SkinHolderAPI.Tests.Catalog;

public class CatalogImportTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("{ not valid json")]
    [InlineData("[]")]
    [InlineData("""{"patterns":{}}""")]
    [InlineData("""{"items":[]}""")]
    [InlineData("""{"items":null}""")]
    [InlineData("""{"items":"bad"}""")]
    [InlineData("""{"items":{"Deep":{"nested":[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]}}}""")]
    public async Task Import_InvalidJsonOrMissingItems_WritesNothingAndReturnsNonZero(string content)
    {
        await using var host = await AuthTestHost.CreateAsync();
        await host.ExecuteAsync(
            "INSERT INTO items (markethashname) VALUES (@name);",
            new NpgsqlParameter("@name", "Existing Item | Untouched"));

        using var tempFile = await TempJsonFile.CreateAsync(content, CancellationToken);
        var handler = new StubHttpHandler((_, _) => throw new InvalidOperationException("No debería consultar CSFloat."));
        using var httpClient = new HttpClient(handler);
        await using var context = CreateContext(host);

        var logic = new CatalogImportLogic(new CatalogSourceDataService(httpClient), new ItemsDataService(context));
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await CatalogImportRunner.RunAsync(logic, tempFile.Path, null, output, error, CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.False(string.IsNullOrWhiteSpace(error.ToString()));
        Assert.Equal(0, handler.RequestCount);
        Assert.Equal(1L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM items;")));
        Assert.Equal("Existing Item | Untouched", await host.ScalarAsync("SELECT markethashname FROM items;"));
    }

    [Fact]
    public async Task Import_HostileEntriesDoublespaceCaseSensitivityCsFloatAndIdempotency()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await host.ExecuteAsync(
            "INSERT INTO items (markethashname) VALUES (@name);",
            new NpgsqlParameter("@name", "Legacy Keep | Factory New"));
        var existingId = Convert.ToInt32(await host.ScalarAsync(
            "SELECT itemid FROM items WHERE markethashname = @name;",
            new NpgsqlParameter("@name", "Legacy Keep | Factory New")));

        var overLengthName = new string('x', 301);
        var primaryJson = $$"""
        {
          "items": {
            "AK-47 | Redline (Field-Tested)": { "buff163_goods_id": 1 },
            "Sticker | NiKo | Paris 2023": {},
            "Sticker | niko | Paris 2023": {},
            "Sticker | Ninjas in Pyjamas | Katowice 2015": {
              "doublespace_name": "Sticker | Ninjas in Pyjamas  | Katowice 2015"
            },
            "Item ' OR 1=1; DROP TABLE items; --": {},
            "Item \\ backslash % percent _ underscore": {},
            "Item $$ dollar $tag$ quoting": {},
            "  Trimmed Name  ": {},
            "   ": {},
            "{{overLengthName}}": {},
            "Bad\u0007Control": {},
            "Bad\nNewline": {},
            "Bad\u0000Null": {},
            "Bad\u0092Mojibake": {},
            "BadNonObject": 123,
            "BadDoublespaceNum": { "doublespace_name": 42 },
            "BadDoublespaceNull": { "doublespace_name": null }
          },
          "patterns": {
            "ignored": { "tier": 1 }
          }
        }
        """;

        var csFloatJson = """
        [
          { "market_hash_name": "AK-47 | Redline (Field-Tested)", "quantity": 10, "min_price": 100 },
          { "market_hash_name": "Souvenir M4A1-S | New Drop (Factory New)", "quantity": 2, "min_price": 500 },
          { "market_hash_name": 123 },
          { "market_hash_name": "Souvenir Charm | Won\u0092t go quietly" },
          42
        ]
        """;

        using var tempFile = await TempJsonFile.CreateAsync(primaryJson, CancellationToken);
        var handler = new StubHttpHandler((request, _) =>
        {
            Assert.Equal(CatalogSourceDataService.DefaultCsFloatUrl, request.RequestUri?.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(csFloatJson, Encoding.UTF8, "application/json")
            });
        });

        using var httpClient = new HttpClient(handler);
        await using var context = CreateContext(host);
        var logic = new CatalogImportLogic(new CatalogSourceDataService(httpClient), new ItemsDataService(context));

        var firstRun = await logic.ImportAsync(tempFile.Path, cancellationToken: CancellationToken);

        Assert.Equal(17, firstRun.PrimaryEntriesRead);
        Assert.Equal(5, firstRun.ComplementaryEntriesRead);
        Assert.Equal(1, firstRun.ComplementaryAdded);
        Assert.Equal(9, firstRun.UniqueValidNames);
        Assert.Equal(9, firstRun.Inserted);
        Assert.Equal(0, firstRun.AlreadyExisting);
        Assert.Null(firstRun.ComplementaryWarning);
        Assert.Equal(1, firstRun.DiscardedByReason[CatalogDiscardReason.Empty]);
        Assert.Equal(1, firstRun.DiscardedByReason[CatalogDiscardReason.TooLong]);
        Assert.Equal(5, firstRun.DiscardedByReason[CatalogDiscardReason.ControlCharacter]);
        Assert.Equal(5, firstRun.DiscardedByReason[CatalogDiscardReason.NonText]);
        Assert.Equal(1, handler.RequestCount);

        var storedItems = await context.Items.AsNoTracking().ToListAsync(CancellationToken);
        Assert.Equal(10, storedItems.Count);
        Assert.Equal(existingId, storedItems.Single(item => item.Markethashname == "Legacy Keep | Factory New").Itemid);

        var storedNames = new HashSet<string>(storedItems.Select(item => item.Markethashname), StringComparer.Ordinal);
        Assert.Contains("AK-47 | Redline (Field-Tested)", storedNames);
        Assert.Contains("Sticker | NiKo | Paris 2023", storedNames);
        Assert.Contains("Sticker | niko | Paris 2023", storedNames);
        Assert.Contains("Sticker | Ninjas in Pyjamas  | Katowice 2015", storedNames);
        Assert.DoesNotContain("Sticker | Ninjas in Pyjamas | Katowice 2015", storedNames);
        Assert.Contains("Item ' OR 1=1; DROP TABLE items; --", storedNames);
        Assert.Contains(@"Item \ backslash % percent _ underscore", storedNames);
        Assert.Contains("Item $$ dollar $tag$ quoting", storedNames);
        Assert.Contains("Trimmed Name", storedNames);
        Assert.Contains("Souvenir M4A1-S | New Drop (Factory New)", storedNames);

        var secondRun = await logic.ImportAsync(tempFile.Path, cancellationToken: CancellationToken);

        Assert.Equal(0, secondRun.Inserted);
        Assert.Equal(9, secondRun.AlreadyExisting);
        Assert.Equal(2, handler.RequestCount);
        Assert.Equal(10L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM items;")));
        Assert.Equal(existingId, Convert.ToInt32(await host.ScalarAsync(
            "SELECT itemid FROM items WHERE markethashname = @name;",
            new NpgsqlParameter("@name", "Legacy Keep | Factory New"))));
    }

    [Theory]
    [InlineData("network")]
    [InlineData("http503")]
    [InlineData("invalid_json")]
    public async Task Import_WhenCsFloatFails_LogsWarningAndImportsPrimaryItems(string failureMode)
    {
        await using var host = await AuthTestHost.CreateAsync();
        var primaryJson = """
        {
          "items": {
            "Chroma Case": {},
            "Gamma Case": {}
          }
        }
        """;

        using var tempFile = await TempJsonFile.CreateAsync(primaryJson, CancellationToken);
        var handler = new StubHttpHandler((_, _) => failureMode switch
        {
            "network" => throw new HttpRequestException("Connection refused"),
            "http503" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)),
            "invalid_json" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("not-json", Encoding.UTF8, "application/json")
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(failureMode))
        });

        using var httpClient = new HttpClient(handler);
        await using var context = CreateContext(host);
        var logic = new CatalogImportLogic(new CatalogSourceDataService(httpClient), new ItemsDataService(context));
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await CatalogImportRunner.RunAsync(logic, tempFile.Path, null, output, error, CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Empty(error.ToString());
        Assert.Contains("Aviso:", output.ToString());
        Assert.Contains("Insertados: 2", output.ToString());
        Assert.Equal(2L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM items;")));
    }

    [Theory]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("ftp://example.test/cs2_marketplaceids.json")]
    public async Task Import_UnsupportedSchemeIsRejectedWithoutReadingOrWriting(string source)
    {
        await using var host = await AuthTestHost.CreateAsync();
        var handler = new StubHttpHandler((_, _) => throw new InvalidOperationException("No debería hacer peticiones."));
        using var httpClient = new HttpClient(handler);
        await using var context = CreateContext(host);
        var logic = new CatalogImportLogic(new CatalogSourceDataService(httpClient), new ItemsDataService(context));
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await CatalogImportRunner.RunAsync(logic, source, null, output, error, CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.Contains("http/https", error.ToString());
        Assert.Equal(0, handler.RequestCount);
        Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM items;")));
    }

    [Fact]
    public async Task ConfiguredClient_RejectsRedirectsAndOversizedDecompressedSources()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var catalogRequests = 0;
        var oversized = GzippedWhitespace(CatalogImportLogic.PrimarySourceMaxBytes + 1);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var server = builder.Build();
        server.MapGet("/found", () => Results.Redirect("/catalog.json"));
        server.MapGet("/moved", () => Results.Redirect("/catalog.json", permanent: true));
        server.MapGet("/catalog.json", () =>
        {
            Interlocked.Increment(ref catalogRequests);
            return Results.Text("""{"items":{"Chroma Case":{}}}""", "application/json");
        });
        server.MapGet("/oversized.json", (HttpContext context) =>
        {
            context.Response.Headers.ContentEncoding = "gzip";
            return Results.Bytes(oversized, "application/json");
        });
        await server.StartAsync(CancellationToken);
        var baseUrl = server.Urls.Single();

        var services = new ServiceCollection();
        services.AddDbContext<SkinHolderDbContext>(options => options.UseNpgsql(host.ConnectionString));
        services.AddCatalogImportServices();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var logic = scope.ServiceProvider.GetRequiredService<ICatalogImportLogic>();

        foreach (var (path, expected) in new[] { ("/found", "302"), ("/moved", "301"), ("/oversized.json", "límite") })
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            Assert.Equal(1, await CatalogImportRunner.RunAsync(logic, baseUrl + path, null, output, error, CancellationToken));
            Assert.Contains(expected, error.ToString());
        }

        Assert.Equal(0, catalogRequests);
        Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM items;")));

        using var primary = await TempJsonFile.CreateAsync("""{"items":{"Chroma Case":{}}}""", CancellationToken);
        foreach (var (complementary, expected) in new[] { (baseUrl + "/oversized.json", "límite"), ("ftp://example.test/price-list", "no es válida") })
        {
            var result = await logic.ImportAsync(primary.Path, complementary, CancellationToken);
            Assert.Contains(expected, result.ComplementaryWarning);
            Assert.Equal(0, result.ComplementaryEntriesRead);
        }

        Assert.Equal(1L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM items;")));
        await server.StopAsync(CancellationToken);
    }

    [Fact]
    public async Task SourceDataService_EnforcesSizeLimitsAndHttpsScheme()
    {
        using var oversizedFile = await TempJsonFile.CreateAsync(new string('a', 100), CancellationToken);
        using var exactFile = await TempJsonFile.CreateAsync(new string('b', 64), CancellationToken);

        var chunkedHandler = new StubHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new NonSeekableMemoryStream(Encoding.UTF8.GetBytes(new string('c', 100))))
        }));
        using var httpClient = new HttpClient(chunkedHandler);
        var service = new CatalogSourceDataService(httpClient);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            service.OpenPrimarySourceAsync(oversizedFile.Path, 64, CancellationToken));

        await using (var exactStream = await service.OpenPrimarySourceAsync(exactFile.Path, 64, CancellationToken))
        using (var reader = new StreamReader(exactStream, Encoding.UTF8))
            Assert.Equal(64, (await reader.ReadToEndAsync(CancellationToken)).Length);

        await using (var chunkedStream = await service.OpenPrimarySourceAsync("https://example.test/catalog.json", 64, CancellationToken))
            await Assert.ThrowsAsync<InvalidDataException>(() => chunkedStream.CopyToAsync(Stream.Null, CancellationToken));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.OpenPrimarySourceAsync("http://example.test/catalog.json", 64, CancellationToken));
        Assert.Equal(1, chunkedHandler.RequestCount);
    }

    private static byte[] GzippedWhitespace(long length)
    {
        var content = new byte[length];
        Array.Fill(content, (byte)' ');
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.SmallestSize))
            gzip.Write(content);
        return compressed.ToArray();
    }

    private static SkinHolderDbContext CreateContext(AuthTestHost host) =>
        new(new DbContextOptionsBuilder<SkinHolderDbContext>().UseNpgsql(host.ConnectionString).Options);

    private sealed class TempJsonFile : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"sh_catalog_test_{Guid.NewGuid():N}.json");

        public static async Task<TempJsonFile> CreateAsync(string content, CancellationToken cancellationToken)
        {
            var file = new TempJsonFile();
            await File.WriteAllTextAsync(file.Path, content, cancellationToken);
            return file;
        }

        public void Dispose()
        {
            if (File.Exists(Path))
                File.Delete(Path);
        }
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return send(request, cancellationToken);
        }
    }

    private sealed class NonSeekableMemoryStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _inner.Dispose();

            base.Dispose(disposing);
        }
    }
}
