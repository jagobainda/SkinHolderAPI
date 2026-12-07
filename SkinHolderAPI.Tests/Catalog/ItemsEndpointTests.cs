using MySql.Data.MySqlClient;
using SkinHolderAPI.DTOs.Auth;
using SkinHolderAPI.Tests.Auth;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace SkinHolderAPI.Tests.Catalog;

public class ItemsEndpointTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetItems_ReturnsOrderedCatalogWithExactJsonShapeAndCaseSensitiveNames()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var seededNames = new[]
        {
            "Sticker | niko | Paris 2023",
            "Sticker | Ninjas in Pyjamas  | Katowice 2015",
            "Chroma Case",
            "Sticker | NiKo | Paris 2023",
            "AK-47 | Redline (Field-Tested)"
        };

        foreach (var name in seededNames)
            await host.ExecuteAsync(
                "INSERT INTO items (markethashname) VALUES (@name);",
                new MySqlParameter("@name", name));

        using var client = await host.LoginAsync(AuthTestHost.Username);
        using var response = await client.GetAsync("/Items", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken);
        Assert.Equal(JsonValueKind.Array, payload.ValueKind);

        var items = new List<(int ItemId, string MarketHashName)>();
        foreach (var element in payload.EnumerateArray())
        {
            var propertyNames = element.EnumerateObject().Select(property => property.Name).Order().ToArray();
            Assert.Equal(["itemId", "marketHashName"], propertyNames);

            var itemId = element.GetProperty("itemId").GetInt32();
            var marketHashName = Assert.IsType<string>(element.GetProperty("marketHashName").GetString());
            Assert.True(itemId > 0);
            items.Add((itemId, marketHashName));
        }

        var expectedOrder = new[]
        {
            "AK-47 | Redline (Field-Tested)",
            "Chroma Case",
            "Sticker | NiKo | Paris 2023",
            "Sticker | Ninjas in Pyjamas  | Katowice 2015",
            "Sticker | niko | Paris 2023"
        };
        Assert.Equal(expectedOrder, items.Select(item => item.MarketHashName));

        var upperNikoId = items.Single(item => item.MarketHashName == "Sticker | NiKo | Paris 2023").ItemId;
        var lowerNikoId = items.Single(item => item.MarketHashName == "Sticker | niko | Paris 2023").ItemId;
        Assert.NotEqual(upperNikoId, lowerNikoId);
    }

    [Fact]
    public async Task GetItems_ReturnsEmptyArrayWhenCatalogIsEmpty()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = await host.LoginAsync(AuthTestHost.Username);
        using var response = await client.GetAsync("/Items", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken);
        Assert.Equal(JsonValueKind.Array, payload.ValueKind);
        Assert.Empty(payload.EnumerateArray());
    }

    [Fact]
    public async Task GetItems_WithoutToken_Returns401()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        using var response = await client.GetAsync("/Items", CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetItems_CompressesWithGzipOnlyWhenAcceptedAndNotOnOtherRoutes()
    {
        await using var host = await AuthTestHost.CreateAsync();
        for (var i = 0; i < 20; i++)
            await host.ExecuteAsync(
                "INSERT INTO items (markethashname) VALUES (@name);",
                new MySqlParameter("@name", $"Item {i:D2} | Case Hardened (Factory New)"));

        using var client = await host.LoginAsync(AuthTestHost.Username);

        using var gzipRequest = new HttpRequestMessage(HttpMethod.Get, "/Items");
        gzipRequest.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        using var gzipResponse = await client.SendAsync(gzipRequest, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, gzipResponse.StatusCode);
        Assert.Contains("gzip", gzipResponse.Content.Headers.ContentEncoding, StringComparer.OrdinalIgnoreCase);

        await using var rawStream = await gzipResponse.Content.ReadAsStreamAsync(CancellationToken);
        await using var decompressedStream = new GZipStream(rawStream, CompressionMode.Decompress);
        using var decompressedDocument = await JsonDocument.ParseAsync(decompressedStream, cancellationToken: CancellationToken);
        Assert.Equal(JsonValueKind.Array, decompressedDocument.RootElement.ValueKind);
        Assert.Equal(20, decompressedDocument.RootElement.GetArrayLength());

        using var plainRequest = new HttpRequestMessage(HttpMethod.Get, "/Items");
        using var plainResponse = await client.SendAsync(plainRequest, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, plainResponse.StatusCode);
        Assert.Empty(plainResponse.Content.Headers.ContentEncoding);
        var plainPayload = await plainResponse.Content.ReadFromJsonAsync<JsonElement>(CancellationToken);
        Assert.Equal(20, plainPayload.GetArrayLength());

        using var authMeRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        authMeRequest.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        using var authMeResponse = await client.SendAsync(authMeRequest, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, authMeResponse.StatusCode);
        Assert.Empty(authMeResponse.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task GetItems_PrefersGzipWhenEverythingIsAcceptedAndCompressesToAReasonableSize()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await host.ExecuteAsync("""
            SET SESSION cte_max_recursion_depth = 20000;
            INSERT INTO items (markethashname)
            WITH RECURSIVE n (i) AS (SELECT 0 UNION ALL SELECT i + 1 FROM n WHERE i < 9999)
            SELECT CONCAT(ELT(1 + i % 6, 'AK-47', 'AWP', 'M4A1-S', 'Glock-18', 'USP-S', 'Desert Eagle'), ' | Skin ', i DIV 30, ' (',
                ELT(1 + i % 5, 'Factory New', 'Minimal Wear', 'Field-Tested', 'Well-Worn', 'Battle-Scarred'), ')')
            FROM n;
            """);
        using var client = await host.LoginAsync(AuthTestHost.Username);

        var (identityEncoding, identity) = await GetItemsBodyAsync(client, "identity");
        var (preferredEncoding, preferred) = await GetItemsBodyAsync(client, "gzip, deflate, br");
        var (brotliEncoding, brotli) = await GetItemsBodyAsync(client, "br");

        Assert.Null(identityEncoding);
        Assert.Equal("gzip", preferredEncoding);
        Assert.Equal("br", brotliEncoding);
        Assert.Equal(identity, await DecompressAsync(new GZipStream(new MemoryStream(preferred), CompressionMode.Decompress)));
        Assert.Equal(identity, await DecompressAsync(new BrotliStream(new MemoryStream(brotli), CompressionMode.Decompress)));
        Assert.InRange(preferred.Length, 1, identity.Length / 10);
        Assert.InRange(brotli.Length, 1, identity.Length / 10);
    }

    [Fact]
    public async Task LoginAndRefresh_AreNotCompressedEvenWhenTheClientAcceptsIt()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Encoding", "gzip, br");

        using var login = await AuthTestHost.AttemptLoginAsync(client, AuthTestHost.Username, AuthTestHost.Password);
        Assert.Empty(login.Content.Headers.ContentEncoding);
        var tokens = await AuthTestHost.ReadAsync<TokenResponse>(login);
        using var refresh = await client.PostAsJsonAsync("/auth/refresh", new { refreshToken = tokens.RefreshToken }, CancellationToken);

        Assert.Empty(refresh.Content.Headers.ContentEncoding);
        Assert.False(string.IsNullOrEmpty((await AuthTestHost.ReadAsync<TokenResponse>(refresh)).AccessToken));
    }

    private static async Task<(string? Encoding, byte[] Body)> GetItemsBodyAsync(HttpClient client, string acceptEncoding)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Items");
        request.Headers.TryAddWithoutValidation("Accept-Encoding", acceptEncoding);
        using var response = await client.SendAsync(request, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (response.Content.Headers.ContentEncoding.SingleOrDefault(), await response.Content.ReadAsByteArrayAsync(CancellationToken));
    }

    private static async Task<byte[]> DecompressAsync(Stream compressed)
    {
        await using (compressed)
        {
            using var decompressed = new MemoryStream();
            await compressed.CopyToAsync(decompressed, CancellationToken);
            return decompressed.ToArray();
        }
    }
}
