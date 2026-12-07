using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using SkinHolderAPI.DataService.Contexts;
using SkinHolderAPI.DataService.UserItems;
using SkinHolderAPI.Models;
using SkinHolderAPI.Tests.Auth;
using System.Net;
using System.Text.Json;

namespace SkinHolderAPI.Tests.Portfolio;

public class UserItemsIntegrationTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UserItems_CreateUpdateAndDeleteValidateRoundAndKeepHistory()
    {
        const string otherUser = "otra.cuenta";
        await using var host = await AuthTestHost.CreateAsync();
        await host.AddUserAsync(otherUser);
        var chroma = await host.AddItemAsync("Chroma Case");
        var upper = await host.AddItemAsync("Sticker | NiKo | Paris 2023");
        var lower = await host.AddItemAsync("Sticker | niko | Paris 2023");
        var userId = await host.UserIdAsync(AuthTestHost.Username);
        var otherUserId = await host.UserIdAsync(otherUser);
        using var client = await host.LoginAsync(AuthTestHost.Username);

        using var empty = await client.GetAsync("/UserItems", CancellationToken);
        Assert.Equal(0, (await empty.ReadJsonAsync(HttpStatusCode.OK)).GetArrayLength());

        using var created = await client.PostAsJsonAsync("/UserItems",
            new { itemId = chroma, cantidad = 3, precioMedioCompra = 2.155m, userId = otherUserId }, CancellationToken);
        var userItem = await created.ReadJsonAsync(HttpStatusCode.Created);
        userItem.AssertKeys("userItemId", "itemId", "marketHashName", "cantidad", "precioMedioCompra");
        Assert.Equal(chroma, userItem.GetProperty("itemId").GetInt32());
        Assert.Equal("Chroma Case", userItem.GetProperty("marketHashName").GetString());
        Assert.Equal(3, userItem.GetProperty("cantidad").GetInt32());
        Assert.Equal(2.16m, userItem.GetProperty("precioMedioCompra").GetDecimal());
        var position = userItem.GetProperty("userItemId").GetInt64();
        Assert.Equal(userId, Assert.IsType<int>(await host.ScalarAsync("SELECT userid FROM useritems WHERE useritemid = @id",
            new NpgsqlParameter("@id", position))));

        using var withoutCost = await client.PostAsJsonAsync("/UserItems", new { itemId = upper, cantidad = 1 }, CancellationToken);
        Assert.Equal(JsonValueKind.Null, (await withoutCost.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("precioMedioCompra").ValueKind);
        using var maximum = await client.PostAsJsonAsync("/UserItems",
            new { itemId = lower, cantidad = 1_000_000, precioMedioCompra = 99_999_999.994m }, CancellationToken);
        Assert.Equal(99_999_999.99m, (await maximum.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("precioMedioCompra").GetDecimal());

        using var duplicate = await client.PostAsJsonAsync("/UserItems", new { itemId = chroma, cantidad = 1 }, CancellationToken);
        await duplicate.AssertProblemAsync(HttpStatusCode.Conflict, "useritem_duplicate");
        using var unknown = await client.PostAsJsonAsync("/UserItems", new { itemId = lower + 1000, cantidad = 1 }, CancellationToken);
        var unknownProblem = await unknown.AssertProblemAsync(HttpStatusCode.BadRequest, "item_not_found");
        Assert.True(unknownProblem.GetProperty("errors").TryGetProperty("itemId", out _));

        foreach (var invalid in new object[]
        {
            new { itemId = chroma, cantidad = 0 },
            new { itemId = chroma, cantidad = 1_000_001 },
            new { itemId = chroma, cantidad = 1, precioMedioCompra = -0.01m },
            new { itemId = chroma, cantidad = 1, precioMedioCompra = 99_999_999.995m }
        })
        {
            using var response = await client.PostAsJsonAsync("/UserItems", invalid, CancellationToken);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal(3L, await host.CountAsync("useritems"));

        using var list = await client.GetAsync("/UserItems", CancellationToken);
        Assert.Equal(new string?[] { "Chroma Case", "Sticker | NiKo | Paris 2023", "Sticker | niko | Paris 2023" },
            (await list.ReadJsonAsync(HttpStatusCode.OK)).Names());

        using var updated = await client.PutAsJsonAsync($"/UserItems/{position}",
            new { cantidad = 5, precioMedioCompra = (decimal?)null, userId = otherUserId }, CancellationToken);
        var updatedItem = await updated.ReadJsonAsync(HttpStatusCode.OK);
        updatedItem.AssertKeys("userItemId", "itemId", "marketHashName", "cantidad", "precioMedioCompra");
        Assert.Equal(position, updatedItem.GetProperty("userItemId").GetInt64());
        Assert.Equal(5, updatedItem.GetProperty("cantidad").GetInt32());
        Assert.Equal(JsonValueKind.Null, updatedItem.GetProperty("precioMedioCompra").ValueKind);

        using var invalidUpdate = await client.PutAsJsonAsync($"/UserItems/{position}", new { cantidad = 0 }, CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalidUpdate.StatusCode);
        using var missingUpdate = await client.PutAsJsonAsync($"/UserItems/{position + 1000}", new { cantidad = 1 }, CancellationToken);
        await missingUpdate.AssertProblemAsync(HttpStatusCode.NotFound, "useritem_not_found");
        using var legacyUpdate = await client.PutAsJsonAsync("/UserItems", new { useritemid = position, cantidad = 0, userid = userId }, CancellationToken);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, legacyUpdate.StatusCode);
        Assert.Equal(5, Assert.IsType<int>(await host.ScalarAsync("SELECT cantidad FROM useritems WHERE useritemid = @id",
            new NpgsqlParameter("@id", position))));

        using var registro = await client.PostAsJsonAsync("/Registros",
            new { precios = new[] { new { itemId = chroma, precioSteam = 3.10m } } }, CancellationToken);
        var registroId = (await registro.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("registroId").GetInt64();

        using var deleted = await client.DeleteAsync($"/UserItems/{position}", CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(2L, await host.CountAsync("useritems"));
        Assert.Equal("5|null|3.10|null|null", await host.PrecioRowAsync(registroId, chroma));
        using var history = await client.GetAsync($"/Registros/{registroId}/precios", CancellationToken);
        var precio = Assert.Single((await history.ReadJsonAsync(HttpStatusCode.OK)).EnumerateArray());
        Assert.Equal("Chroma Case", precio.GetProperty("marketHashName").GetString());
        Assert.Equal(5, precio.GetProperty("cantidad").GetInt32());

        using var deletedAgain = await client.DeleteAsync($"/UserItems/{position}", CancellationToken);
        await deletedAgain.AssertProblemAsync(HttpStatusCode.NotFound, "useritem_not_found");
    }

    [Fact]
    public async Task UpdateUserItem_ValidatesLimitsRoundsKeepsZeroCostAndIgnoresItemId()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var chroma = await host.AddItemAsync("Chroma Case");
        var gamma = await host.AddItemAsync("Gamma Case");
        using var client = await host.LoginAsync(AuthTestHost.Username);

        using var created = await client.PostAsJsonAsync("/UserItems", new { itemId = chroma, cantidad = 2, precioMedioCompra = 0m }, CancellationToken);
        var userItem = await created.ReadJsonAsync(HttpStatusCode.Created);
        Assert.Equal("0.00", userItem.GetProperty("precioMedioCompra").GetRawText());
        var position = userItem.GetProperty("userItemId").GetInt64();

        foreach (var invalid in new object[]
        {
            new { cantidad = 1_000_001 },
            new { cantidad = 1, precioMedioCompra = -0.01m },
            new { cantidad = 1, precioMedioCompra = 99_999_999.995m }
        })
        {
            using var response = await client.PutAsJsonAsync($"/UserItems/{position}", invalid, CancellationToken);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal($"{chroma}|2|0.00", await PositionRowAsync(host, position));

        using var updated = await client.PutAsJsonAsync($"/UserItems/{position}",
            new { itemId = gamma, cantidad = 1_000_000, precioMedioCompra = 2.155m }, CancellationToken);
        var updatedItem = await updated.ReadJsonAsync(HttpStatusCode.OK);
        Assert.Equal(chroma, updatedItem.GetProperty("itemId").GetInt32());
        Assert.Equal("Chroma Case", updatedItem.GetProperty("marketHashName").GetString());
        Assert.Equal(2.16m, updatedItem.GetProperty("precioMedioCompra").GetDecimal());
        Assert.Equal($"{chroma}|1000000|2.16", await PositionRowAsync(host, position));
    }

    [Fact]
    public async Task CreateUserItem_DuplicateIsDetectedWithoutADatabaseError()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var chroma = await host.AddItemAsync("Chroma Case");
        var userId = await host.UserIdAsync(AuthTestHost.Username);
        await host.ExecuteAsync("INSERT INTO useritems (userid, itemid, cantidad) VALUES (@userId, @itemId, 1)",
            new NpgsqlParameter("@userId", userId), new NpgsqlParameter("@itemId", chroma));
        var errors = new List<string>();
        await using var context = new SkinHolderDbContext(new DbContextOptionsBuilder<SkinHolderDbContext>()
            .UseNpgsql(host.ConnectionString).LogTo(errors.Add, LogLevel.Error).Options);

        var created = await new UserItemsDataService(context)
            .CreateUserItemAsync(new Useritem { Userid = userId, Itemid = chroma, Cantidad = 2 }, CancellationToken);

        Assert.False(created);
        Assert.Empty(errors);
        Assert.Equal(1L, await host.CountAsync("useritems"));
    }

    [Fact]
    public async Task CreateUserItem_ConcurrentDuplicatesReturnOneCreatedAndTheRestConflict()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var chroma = await host.AddItemAsync("Chroma Case");
        using var client = await host.LoginAsync(AuthTestHost.Username);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => client.PostAsJsonAsync("/UserItems", new { itemId = chroma, cantidad = 1 }, CancellationToken)));
        foreach (var response in responses)
            using (response)
                if (response.StatusCode != HttpStatusCode.Created)
                    await response.AssertProblemAsync(HttpStatusCode.Conflict, "useritem_duplicate");

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(1L, await host.CountAsync("useritems"));
    }

    private static async Task<string> PositionRowAsync(AuthTestHost host, long position) =>
        Assert.IsType<string>(await host.ScalarAsync("SELECT CONCAT_WS('|', itemid, cantidad, preciomediocompra) FROM useritems WHERE useritemid = @id",
            new NpgsqlParameter("@id", position)));
}
