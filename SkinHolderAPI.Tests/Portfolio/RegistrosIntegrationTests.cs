using Npgsql;
using SkinHolderAPI.Tests.Auth;
using SkinHolderAPI.Utils;
using System.Net;
using System.Text.Json;

namespace SkinHolderAPI.Tests.Portfolio;

public class RegistrosIntegrationTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateRegistro_CopiesPositionsComputesTotalsAndServesExactJson()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var redline = await host.AddItemAsync("AK-47 | Redline (Field-Tested)");
        var chroma = await host.AddItemAsync("Chroma Case");
        var sticker = await host.AddItemAsync("Sticker | niko | Paris 2023");
        using var client = await host.LoginAsync(AuthTestHost.Username);
        var positions = new Dictionary<int, long>();
        foreach (var (itemId, cantidad, cost) in new (int, int, decimal?)[] { (redline, 3, 2.15m), (chroma, 2, null), (sticker, 7, 0.5m) })
        {
            using var created = await client.PostAsJsonAsync("/UserItems", new { itemId, cantidad, precioMedioCompra = cost }, CancellationToken);
            positions[itemId] = (await created.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("userItemId").GetInt64();
        }

        var beforeUtc = DateTime.UtcNow;
        using var response = await client.PostAsJsonAsync("/Registros", new
        {
            userId = 999,
            precios = new object[]
            {
                new { itemId = sticker, precioSteam = (decimal?)null, precioCsFloat = (decimal?)null, precioBuff = (decimal?)null },
                new { itemId = redline, precioSteam = 3.10m, precioCsFloat = 2.95m, precioBuff = (decimal?)null },
                new { itemId = chroma, precioSteam = 1.005m }
            }
        }, CancellationToken);
        var afterUtc = DateTime.UtcNow;
        var registro = await response.ReadJsonAsync(HttpStatusCode.Created);
        registro.AssertKeys("registroId", "fechaHora", "totalSteam", "totalCsFloat", "totalBuff");
        Assert.Equal(11.32m, registro.GetProperty("totalSteam").GetDecimal());
        Assert.Equal(8.85m, registro.GetProperty("totalCsFloat").GetDecimal());
        Assert.Equal(JsonValueKind.Null, registro.GetProperty("totalBuff").ValueKind);
        var fechaHora = registro.GetProperty("fechaHora").GetDateTimeOffset();
        Assert.Equal(SpainTime.ToOffset(fechaHora.DateTime).Offset, fechaHora.Offset);
        Assert.Equal(0, fechaHora.Ticks % TimeSpan.TicksPerSecond);
        AuthTestHost.AssertMadridWallTimeInUtcRange(fechaHora.DateTime, beforeUtc, afterUtc);
        var registroId = registro.GetProperty("registroId").GetInt64();
        Assert.Equal(await host.UserIdAsync(AuthTestHost.Username), Assert.IsType<int>(await host.ScalarAsync(
            "SELECT userid FROM registros WHERE registroid = @id", new NpgsqlParameter("@id", registroId))));
        Assert.Equal("3|2.15|3.10|2.95|null", await host.PrecioRowAsync(registroId, redline));
        Assert.Equal("2|null|1.01|null|null", await host.PrecioRowAsync(registroId, chroma));
        Assert.Equal("7|0.50|null|null|null", await host.PrecioRowAsync(registroId, sticker));

        using var updated = await client.PutAsJsonAsync($"/UserItems/{positions[redline]}", new { cantidad = 10, precioMedioCompra = 9m }, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        using var preciosResponse = await client.GetAsync($"/Registros/{registroId}/precios", CancellationToken);
        var precios = await preciosResponse.ReadJsonAsync(HttpStatusCode.OK);
        Assert.Equal(new string?[] { "AK-47 | Redline (Field-Tested)", "Chroma Case", "Sticker | niko | Paris 2023" }, precios.Names());
        var first = precios[0];
        first.AssertKeys("itemId", "marketHashName", "cantidad", "precioMedioCompra", "precioSteam", "precioCsFloat", "precioBuff");
        Assert.Equal(redline, first.GetProperty("itemId").GetInt32());
        Assert.Equal(3, first.GetProperty("cantidad").GetInt32());
        Assert.Equal(2.15m, first.GetProperty("precioMedioCompra").GetDecimal());
        Assert.Equal(3.10m, first.GetProperty("precioSteam").GetDecimal());
        Assert.Equal(2.95m, first.GetProperty("precioCsFloat").GetDecimal());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("precioBuff").ValueKind);
        Assert.Equal(1.01m, precios[1].GetProperty("precioSteam").GetDecimal());
        Assert.Equal(JsonValueKind.Null, precios[1].GetProperty("precioMedioCompra").ValueKind);

        using var unpricedResponse = await client.PostAsJsonAsync("/Registros", new { precios = new[] { new { itemId = chroma } } }, CancellationToken);
        var unpriced = await unpricedResponse.ReadJsonAsync(HttpStatusCode.Created);
        Assert.All(new[] { "totalSteam", "totalCsFloat", "totalBuff" },
            total => Assert.Equal(JsonValueKind.Null, unpriced.GetProperty(total).ValueKind));

        using var lastResponse = await client.GetAsync("/Registros/last", CancellationToken);
        var last = await lastResponse.ReadJsonAsync(HttpStatusCode.OK);
        last.AssertKeys("registroId", "fechaHora", "totalSteam", "totalCsFloat", "totalBuff");
        Assert.Equal(unpriced.GetProperty("registroId").GetInt64(), last.GetProperty("registroId").GetInt64());
        Assert.Equal(unpriced.GetProperty("fechaHora").GetString(), last.GetProperty("fechaHora").GetString());
    }

    [Fact]
    public async Task CreateRegistro_StoresMadridWallTimeAndServesItWithTheMadridOffset()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var chroma = await host.AddItemAsync("Chroma Case");
        using var client = await host.LoginAsync(AuthTestHost.Username);
        using var position = await client.PostAsJsonAsync("/UserItems", new { itemId = chroma, cantidad = 1 }, CancellationToken);
        Assert.Equal(HttpStatusCode.Created, position.StatusCode);

        var beforeUtc = DateTime.UtcNow;
        using var response = await client.PostAsJsonAsync("/Registros", new { precios = new[] { new { itemId = chroma, precioSteam = 1m } } }, CancellationToken);
        var afterUtc = DateTime.UtcNow;
        var registro = await response.ReadJsonAsync(HttpStatusCode.Created);

        var stored = Assert.IsType<DateTime>(await host.ScalarAsync("SELECT fechahora FROM registros WHERE registroid = @id",
            new NpgsqlParameter("@id", registro.GetProperty("registroId").GetInt64())));
        AuthTestHost.AssertMadridWallTimeInUtcRange(stored, beforeUtc, afterUtc);
        var fechaHora = registro.GetProperty("fechaHora").GetDateTimeOffset();
        Assert.Equal(stored, fechaHora.DateTime);
        Assert.Equal(SpainTime.Zone.GetUtcOffset(stored), fechaHora.Offset);
    }

    [Fact]
    public async Task CreateRegistro_RejectsInvalidPreciosWithoutWritingAnything()
    {
        const string otherUser = "otra.cuenta";
        await using var host = await AuthTestHost.CreateAsync();
        await host.AddUserAsync(otherUser);
        var owned = await host.AddItemAsync("Chroma Case");
        var foreign = await host.AddItemAsync("Operation Breakout Weapon Case");
        await host.ExecuteAsync("INSERT INTO useritems (userid, itemid, cantidad) VALUES (@userId, @itemId, 1)",
            new NpgsqlParameter("@userId", await host.UserIdAsync(otherUser)), new NpgsqlParameter("@itemId", foreign));
        using var client = await host.LoginAsync(AuthTestHost.Username);
        using var position = await client.PostAsJsonAsync("/UserItems", new { itemId = owned, cantidad = 1_000_000 }, CancellationToken);
        Assert.Equal(HttpStatusCode.Created, position.StatusCode);

        foreach (var body in new object[]
        {
            new { },
            new { precios = Array.Empty<object>() },
            new { precios = new object?[] { null } },
            new { precios = Enumerable.Range(1, 251).Select(itemId => new { itemId }).ToArray() },
            new { precios = new[] { new { itemId = owned }, new { itemId = owned } } },
            new { precios = new[] { new { itemId = owned, precioSteam = 1m }, new { itemId = foreign, precioSteam = 1m } } },
            new { precios = new[] { new { itemId = foreign + 1000, precioSteam = 1m } } },
            new { precios = new[] { new { itemId = owned, precioSteam = 0m } } },
            new { precios = new[] { new { itemId = owned, precioSteam = 0.004m } } },
            new { precios = new[] { new { itemId = owned, precioSteam = 100_000_000m } } },
            new { precios = new[] { new { itemId = owned, precioBuff = -1m } } },
            new { precios = new[] { new { itemId = owned, precioCsFloat = 99_999_999.99m } } }
        })
        {
            using var response = await client.PostAsJsonAsync("/Registros", body, CancellationToken);
            var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "registro_precios_invalid");
            Assert.True(problem.GetProperty("errors").TryGetProperty("precios", out _));
        }

        using var nullList = await client.PostAsJsonAsync("/Registros", new { precios = (object?)null }, CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, nullList.StatusCode);
        Assert.Equal(0L, await host.CountAsync("registros"));
        Assert.Equal(0L, await host.CountAsync("itemprecio"));

        using var boundary = await client.PostAsJsonAsync("/Registros",
            new { precios = new[] { new { itemId = owned, precioCsFloat = 0.005m } } }, CancellationToken);
        Assert.Equal(10_000m, (await boundary.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("totalCsFloat").GetDecimal());
        Assert.Equal(1L, await host.CountAsync("registros"));
        Assert.Equal(1L, await host.CountAsync("itemprecio"));
    }

    [Fact]
    public async Task Registros_ListNewestFirstServeLastAndDeleteWithCascade()
    {
        const string otherUser = "otra.cuenta";
        await using var host = await AuthTestHost.CreateAsync();
        await host.AddUserAsync(otherUser);
        var chroma = await host.AddItemAsync("Chroma Case");
        using var client = await host.LoginAsync(AuthTestHost.Username);

        using var empty = await client.GetAsync("/Registros", CancellationToken);
        Assert.Equal(0, (await empty.ReadJsonAsync(HttpStatusCode.OK)).GetArrayLength());
        using var noLast = await client.GetAsync("/Registros/last", CancellationToken);
        await noLast.AssertProblemAsync(HttpStatusCode.NotFound, "registro_not_found");

        await host.ExecuteAsync("""
            INSERT INTO registros (registroid, userid, fechahora, totalsteam, totalcsfloat, totalbuff) VALUES
            (11, @userId, '2026-01-15 10:00:00', 10.50, NULL, 9.25),
            (12, @userId, '2026-07-01 10:00:00', 20.00, 19.00, NULL),
            (13, @userId, '2026-07-01 10:00:00', NULL, NULL, NULL),
            (14, @userId, '2025-12-31 23:59:59', 5.00, 4.00, 3.00),
            (15, @otherUserId, '2027-01-01 00:00:00', 1.00, 1.00, 1.00);
            INSERT INTO itemprecio (registroid, itemid, cantidad, preciosteam) VALUES (12, @itemId, 2, 10.00), (13, @itemId, 2, NULL);
            """, new NpgsqlParameter("@userId", await host.UserIdAsync(AuthTestHost.Username)),
            new NpgsqlParameter("@otherUserId", await host.UserIdAsync(otherUser)), new NpgsqlParameter("@itemId", chroma));

        using var listResponse = await client.GetAsync("/Registros", CancellationToken);
        var registros = await listResponse.ReadJsonAsync(HttpStatusCode.OK);
        Assert.Equal(new long[] { 13, 12, 11, 14 }, registros.EnumerateArray().Select(registro => registro.GetProperty("registroId").GetInt64()));
        var january = registros[2];
        january.AssertKeys("registroId", "fechaHora", "totalSteam", "totalCsFloat", "totalBuff");
        Assert.Equal("2026-01-15T10:00:00+01:00", january.GetProperty("fechaHora").GetString());
        Assert.Equal(10.50m, january.GetProperty("totalSteam").GetDecimal());
        Assert.Equal(JsonValueKind.Null, january.GetProperty("totalCsFloat").ValueKind);
        Assert.Equal(9.25m, january.GetProperty("totalBuff").GetDecimal());
        Assert.Equal("2026-07-01T10:00:00+02:00", registros[1].GetProperty("fechaHora").GetString());

        using var lastResponse = await client.GetAsync("/Registros/last", CancellationToken);
        Assert.Equal(13, (await lastResponse.ReadJsonAsync(HttpStatusCode.OK)).GetProperty("registroId").GetInt64());

        using var deleted = await client.DeleteAsync("/Registros/13", CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(0L, Assert.IsType<long>(await host.ScalarAsync("SELECT COUNT(*) FROM itemprecio WHERE registroid = 13")));
        Assert.Equal(1L, Assert.IsType<long>(await host.ScalarAsync("SELECT COUNT(*) FROM itemprecio WHERE registroid = 12")));
        using var deletedAgain = await client.DeleteAsync("/Registros/13", CancellationToken);
        await deletedAgain.AssertProblemAsync(HttpStatusCode.NotFound, "registro_not_found");
        using var deletedPrecios = await client.GetAsync("/Registros/13/precios", CancellationToken);
        await deletedPrecios.AssertProblemAsync(HttpStatusCode.NotFound, "registro_not_found");
        using var foreign = await client.DeleteAsync("/Registros/15", CancellationToken);
        await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "registro_not_found");

        using var legacyLast = await client.GetAsync("/Registros/GetLastRegistro", CancellationToken);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, legacyLast.StatusCode);
        using var legacyDelete = await client.DeleteAsync("/Registros?registroId=12", CancellationToken);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, legacyDelete.StatusCode);
        using var legacyPrecios = await client.GetAsync("/ItemPrecio/12", CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, legacyPrecios.StatusCode);
        Assert.Equal(4L, await host.CountAsync("registros"));
    }

    [Fact]
    public async Task CreateRegistro_AcceptsTheMaximumListAndRejectsAccumulatedTotalOverflow()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await host.ExecuteAsync("""
            INSERT INTO items (itemid, markethashname)
            SELECT i, CONCAT('Sticker | Batch ', i) FROM generate_series(1, 250) AS i;
            INSERT INTO useritems (userid, itemid, cantidad) SELECT @userId, itemid, 1000000 FROM items;
            """, new NpgsqlParameter("@userId", await host.UserIdAsync(AuthTestHost.Username)));
        using var client = await host.LoginAsync(AuthTestHost.Username);

        using var overflow = await client.PostAsJsonAsync("/Registros",
            new { precios = Enumerable.Range(1, 11).Select(itemId => new { itemId, precioBuff = 99_999.99m }).ToArray() }, CancellationToken);
        await overflow.AssertProblemAsync(HttpStatusCode.BadRequest, "registro_precios_invalid");
        Assert.Equal(0L, await host.CountAsync("registros"));
        Assert.Equal(0L, await host.CountAsync("itemprecio"));

        using var maximum = await client.PostAsJsonAsync("/Registros", new
        {
            precios = Enumerable.Range(1, 250).Select(itemId => new { itemId, precioSteam = 0.01m, precioBuff = itemId <= 10 ? 99_999.99m : (decimal?)null }).ToArray()
        }, CancellationToken);
        var registro = await maximum.ReadJsonAsync(HttpStatusCode.Created);
        Assert.Equal(2_500_000m, registro.GetProperty("totalSteam").GetDecimal());
        Assert.Equal(999_999_900_000m, registro.GetProperty("totalBuff").GetDecimal());
        Assert.Equal(JsonValueKind.Null, registro.GetProperty("totalCsFloat").ValueKind);
        Assert.Equal(250L, await host.CountAsync("itemprecio"));
        Assert.Equal("999999900000.00", Assert.IsType<string>(await host.ScalarAsync("SELECT totalbuff::text FROM registros")));
    }

    [Fact]
    public async Task CreateRegistro_IgnoresClientQuantitiesCostsTotalsAndDate()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var chroma = await host.AddItemAsync("Chroma Case");
        using var client = await host.LoginAsync(AuthTestHost.Username);
        using var position = await client.PostAsJsonAsync("/UserItems", new { itemId = chroma, cantidad = 2, precioMedioCompra = 1.50m }, CancellationToken);
        Assert.Equal(HttpStatusCode.Created, position.StatusCode);

        var beforeUtc = DateTime.UtcNow;
        using var response = await client.PostAsJsonAsync("/Registros", new
        {
            cantidad = 500,
            precioMedioCompra = 0.01m,
            totalSteam = 1_000_000m,
            fechaHora = "2000-01-01T00:00:00+01:00",
            precios = new[] { new { itemId = chroma, precioSteam = 3.10m, cantidad = 500, precioMedioCompra = 0.01m, totalSteam = 9m } }
        }, CancellationToken);
        var afterUtc = DateTime.UtcNow;

        var registro = await response.ReadJsonAsync(HttpStatusCode.Created);
        Assert.Equal(6.20m, registro.GetProperty("totalSteam").GetDecimal());
        var fechaHora = registro.GetProperty("fechaHora").GetDateTimeOffset();
        Assert.Equal(SpainTime.ToOffset(fechaHora.DateTime).Offset, fechaHora.Offset);
        AuthTestHost.AssertMadridWallTimeInUtcRange(fechaHora.DateTime, beforeUtc, afterUtc);
        Assert.Equal("2|1.50|3.10|null|null", await host.PrecioRowAsync(registro.GetProperty("registroId").GetInt64(), chroma));
    }

    [Fact]
    public async Task CreateRegistro_ConcurrentRequestsAndPositionDeletesNeverLeavePartialRegistros()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var chroma = await host.AddItemAsync("Chroma Case");
        var gamma = await host.AddItemAsync("Gamma Case");
        using var client = await host.LoginAsync(AuthTestHost.Username);
        var positions = new Dictionary<int, long>();
        foreach (var itemId in new[] { chroma, gamma })
        {
            using var created = await client.PostAsJsonAsync("/UserItems", new { itemId, cantidad = 2 }, CancellationToken);
            positions[itemId] = (await created.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("userItemId").GetInt64();
        }

        var body = new { precios = new[] { new { itemId = chroma, precioSteam = 1m }, new { itemId = gamma, precioSteam = 2m } } };
        var simultaneous = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => client.PostAsJsonAsync("/Registros", body, CancellationToken)));
        foreach (var response in simultaneous)
            using (response)
                Assert.Equal(6m, (await response.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("totalSteam").GetDecimal());

        var create = client.PostAsJsonAsync("/Registros", body, CancellationToken);
        var delete = client.DeleteAsync($"/UserItems/{positions[gamma]}", CancellationToken);
        using var racedCreate = await create;
        using var racedDelete = await delete;

        Assert.Equal(HttpStatusCode.NoContent, racedDelete.StatusCode);
        Assert.Contains(racedCreate.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.BadRequest });
        Assert.Equal(racedCreate.StatusCode == HttpStatusCode.Created ? 3L : 2L, await host.CountAsync("registros"));
        Assert.Equal(0L, Assert.IsType<long>(await host.ScalarAsync(
            "SELECT COUNT(*) FROM registros WHERE (SELECT COUNT(*) FROM itemprecio WHERE itemprecio.registroid = registros.registroid) <> 2")));
    }
}
