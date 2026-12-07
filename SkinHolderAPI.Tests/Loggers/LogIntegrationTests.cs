using Npgsql;
using SkinHolderAPI.Tests.Auth;
using System.Net;

namespace SkinHolderAPI.Tests.Loggers;

public class LogIntegrationTests
{
    [Fact]
    public async Task AddLog_StoresTheTokenUserEvenWhenTheBodyNamesAnotherUser()
    {
        const string otherUser = "otra.cuenta";
        const string description = "Diagnostic message";
        await using var host = await AuthTestHost.CreateAsync();
        await host.AddUserAsync(otherUser);
        using var client = await host.LoginAsync(AuthTestHost.Username);

        using var response = await client.PostAsJsonAsync("/Log/AddLog", new
        {
            logDescription = description,
            logTypeId = 1,
            logPlaceId = 2,
            userId = await host.UserIdAsync(otherUser)
        }, TestContext.Current.CancellationToken);

        Assert.True(await AuthTestHost.ReadAsync<bool>(response));
        var storedUserId = await host.LogScalarAsync(
            "SELECT userid FROM logger WHERE logdescription = @description AND logtypeid = 1 AND logplaceid = 2",
            new NpgsqlParameter("@description", description));
        Assert.Equal(await host.UserIdAsync(AuthTestHost.Username), Assert.IsType<int>(storedUserId));
    }

    [Fact]
    public async Task AddLog_WithoutTokenReturns401AndWritesNothing()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();

        using var response = await client.PostAsJsonAsync("/Log/AddLog", new { logDescription = "Diagnostic message", logTypeId = 1, logPlaceId = 2 },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0L, await host.LogScalarAsync("SELECT COUNT(*) FROM logger"));
    }

    [Theory]
    [InlineData(" ", 1, 2)]
    [InlineData("Diagnostic message", 0, 2)]
    [InlineData("Diagnostic message", 1, 4)]
    [InlineData("Diagnostic\0message", 1, 2)]
    public async Task AddLog_InvalidFieldsReturnValidationProblem(string logDescription, int logTypeId, int logPlaceId)
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = await host.LoginAsync(AuthTestHost.Username);

        using var response = await client.PostAsJsonAsync("/Log/AddLog", new { logDescription, logTypeId, logPlaceId },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(0L, await host.LogScalarAsync("SELECT COUNT(*) FROM logger"));
    }
}
