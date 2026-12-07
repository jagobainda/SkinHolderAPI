using Npgsql;
using SkinHolderAPI.Tests.Auth;
using System.Net;
using System.Text.Json;

namespace SkinHolderAPI.Tests.Portfolio;

internal static class PortfolioTestExtensions
{
    public static async Task<int> AddItemAsync(this AuthTestHost host, string marketHashName)
    {
        await host.ExecuteAsync("INSERT INTO items (markethashname) VALUES (@name)", new NpgsqlParameter("@name", marketHashName));
        return Assert.IsType<int>(await host.ScalarAsync("SELECT itemid FROM items WHERE markethashname = @name",
            new NpgsqlParameter("@name", marketHashName)));
    }

    public static async Task<long> CountAsync(this AuthTestHost host, string table) =>
        Assert.IsType<long>(await host.ScalarAsync($"SELECT COUNT(*) FROM {table}"));

    public static async Task<string> PrecioRowAsync(this AuthTestHost host, long registroId, int itemId) =>
        Assert.IsType<string>(await host.ScalarAsync("""
            SELECT CONCAT_WS('|', cantidad, COALESCE(preciomediocompra::text, 'null'), COALESCE(preciosteam::text, 'null'),
                COALESCE(preciocsfloat::text, 'null'), COALESCE(preciobuff::text, 'null'))
            FROM itemprecio WHERE registroid = @registroId AND itemid = @itemId
            """, new NpgsqlParameter("@registroId", registroId), new NpgsqlParameter("@itemId", itemId)));

    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    public static async Task<JsonElement> AssertProblemAsync(this HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.ReadJsonAsync(status);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        return problem;
    }

    public static void AssertKeys(this JsonElement element, params string[] keys) =>
        Assert.Equal(keys, element.EnumerateObject().Select(property => property.Name));

    public static string?[] Names(this JsonElement array) =>
        array.EnumerateArray().Select(element => element.GetProperty("marketHashName").GetString()).ToArray();
}
