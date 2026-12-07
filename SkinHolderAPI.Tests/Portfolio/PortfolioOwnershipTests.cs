using MySql.Data.MySqlClient;
using SkinHolderAPI.Tests.Auth;
using System.Net;

namespace SkinHolderAPI.Tests.Portfolio;

public class PortfolioOwnershipTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OtherUser_GetsNotFoundForForeignPositionsAndRegistrosWithoutChangingThem()
    {
        const string otherUser = "otra.cuenta";
        await using var host = await AuthTestHost.CreateAsync();
        await host.AddUserAsync(otherUser);
        var chroma = await host.AddItemAsync("Chroma Case");
        var ownerId = await host.UserIdAsync(AuthTestHost.Username);
        var otherUserId = await host.UserIdAsync(otherUser);
        using var owner = await host.LoginAsync(AuthTestHost.Username);
        using var other = await host.LoginAsync(otherUser);

        using var created = await owner.PostAsJsonAsync("/UserItems", new { itemId = chroma, cantidad = 3, precioMedioCompra = 2.15m }, CancellationToken);
        var position = (await created.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("userItemId").GetInt64();
        using var registro = await owner.PostAsJsonAsync("/Registros",
            new { precios = new[] { new { itemId = chroma, precioSteam = 3.10m } } }, CancellationToken);
        var registroId = (await registro.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("registroId").GetInt64();

        using var update = await other.PutAsJsonAsync($"/UserItems/{position}", new { cantidad = 9, precioMedioCompra = 1m }, CancellationToken);
        await update.AssertProblemAsync(HttpStatusCode.NotFound, "useritem_not_found");
        using var deletePosition = await other.DeleteAsync($"/UserItems/{position}", CancellationToken);
        await deletePosition.AssertProblemAsync(HttpStatusCode.NotFound, "useritem_not_found");
        using var precios = await other.GetAsync($"/Registros/{registroId}/precios", CancellationToken);
        await precios.AssertProblemAsync(HttpStatusCode.NotFound, "registro_not_found");
        using var deleteRegistro = await other.DeleteAsync($"/Registros/{registroId}", CancellationToken);
        await deleteRegistro.AssertProblemAsync(HttpStatusCode.NotFound, "registro_not_found");
        using var last = await other.GetAsync("/Registros/last", CancellationToken);
        await last.AssertProblemAsync(HttpStatusCode.NotFound, "registro_not_found");
        using var positions = await other.GetAsync("/UserItems", CancellationToken);
        Assert.Equal(0, (await positions.ReadJsonAsync(HttpStatusCode.OK)).GetArrayLength());
        using var registros = await other.GetAsync("/Registros", CancellationToken);
        Assert.Equal(0, (await registros.ReadJsonAsync(HttpStatusCode.OK)).GetArrayLength());
        using var foreignSnapshot = await other.PostAsJsonAsync("/Registros",
            new { precios = new[] { new { itemId = chroma, precioSteam = 1m } } }, CancellationToken);
        await foreignSnapshot.AssertProblemAsync(HttpStatusCode.BadRequest, "registro_precios_invalid");

        Assert.Equal("3|2.15", Assert.IsType<string>(await host.ScalarAsync(
            "SELECT CONCAT_WS('|', cantidad, preciomediocompra) FROM useritems WHERE useritemid = @id AND userid = @userId",
            new MySqlParameter("@id", position), new MySqlParameter("@userId", ownerId))));
        Assert.Equal(1L, await host.CountAsync("registros"));
        Assert.Equal("3|2.15|3.10|null|null", await host.PrecioRowAsync(registroId, chroma));

        using var ownPosition = await other.PostAsJsonAsync("/UserItems", new { itemId = chroma, cantidad = 1, userId = ownerId }, CancellationToken);
        var ownPositionId = (await ownPosition.ReadJsonAsync(HttpStatusCode.Created)).GetProperty("userItemId").GetInt64();
        Assert.Equal(otherUserId, Assert.IsType<int>(await host.ScalarAsync("SELECT userid FROM useritems WHERE useritemid = @id",
            new MySqlParameter("@id", ownPositionId))));
        using var ownerPositions = await owner.GetAsync("/UserItems", CancellationToken);
        var ownerPosition = Assert.Single((await ownerPositions.ReadJsonAsync(HttpStatusCode.OK)).EnumerateArray());
        Assert.Equal(position, ownerPosition.GetProperty("userItemId").GetInt64());
    }
}
