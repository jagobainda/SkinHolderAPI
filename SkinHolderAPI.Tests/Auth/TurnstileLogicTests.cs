using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using SkinHolderAPI.Application.Auth;
using System.Net;

namespace SkinHolderAPI.Tests.Auth;

public class TurnstileLogicTests
{
    private const string IpAddress = "192.0.2.10";
    private const string WidgetToken = "<test-widget-token>";
    private const string Secret = "<test-siteverify-key>";

    [Fact]
    public async Task Verify_SendsOneFormRequestAndAcceptsValidResult()
    {
        var handler = new SiteverifyHandler(async (request, cancellationToken) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://challenges.cloudflare.com/turnstile/v0/siteverify", request.RequestUri?.AbsoluteUri);
            Assert.Equal("application/x-www-form-urlencoded", request.Content?.Headers.ContentType?.MediaType);

            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
            Assert.True(form["secret"] == Secret);
            Assert.True(form["response"] == WidgetToken);
            Assert.Equal(IpAddress, form["remoteip"].ToString());
            Assert.True(Guid.TryParse(form["idempotency_key"], out _));
            return Respond("""{"success":true,"hostname":"example.com","action":"login"}""");
        });
        using var client = new HttpClient(handler);

        var result = await Create(client).VerifyAsync(WidgetToken, IpAddress, TestContext.Current.CancellationToken);

        Assert.Null(result);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("""{"success":false}""")]
    [InlineData("""{"success":true,"hostname":"elsewhere.example","action":"login"}""")]
    [InlineData("""{"success":true,"hostname":"example.com","action":"other"}""")]
    [InlineData("""{"success":true,"hostname":"example.com"}""")]
    public async Task Verify_ProviderRejectionReturns400(string body)
    {
        var handler = new SiteverifyHandler((_, _) => Task.FromResult(Respond(body)));
        using var client = new HttpClient(handler);

        var result = await Create(client).VerifyAsync(WidgetToken, IpAddress, TestContext.Current.CancellationToken);

        Assert.Equal(AuthErrors.TurnstileFailed, result);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Verify_EmptyExpectedActionAcceptsDevelopmentResponse()
    {
        using var client = new HttpClient(new SiteverifyHandler((_, _) =>
            Task.FromResult(Respond("""{"success":true,"hostname":"example.com"}"""))));

        var result = await Create(client, "").VerifyAsync(WidgetToken, IpAddress, TestContext.Current.CancellationToken);

        Assert.Null(result);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "invalid-json")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.BadGateway, """{"success":true,"hostname":"example.com","action":"login"}""")]
    public async Task Verify_InvalidProviderResponseReturns503(HttpStatusCode status, string body)
    {
        var handler = new SiteverifyHandler((_, _) => Task.FromResult(Respond(body, status)));
        using var client = new HttpClient(handler);

        var result = await Create(client).VerifyAsync(WidgetToken, IpAddress, TestContext.Current.CancellationToken);

        Assert.Equal(AuthErrors.TurnstileUnavailable, result);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Verify_NetworkFailureReturns503()
    {
        var handler = new SiteverifyHandler((_, _) => throw new HttpRequestException());
        using var client = new HttpClient(handler);

        var result = await Create(client).VerifyAsync(WidgetToken, IpAddress, TestContext.Current.CancellationToken);

        Assert.Equal(AuthErrors.TurnstileUnavailable, result);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Verify_TimeoutReturns503WithoutRetry()
    {
        var handler = new SiteverifyHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return Respond("{}");
        });
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromMilliseconds(100) };

        var result = await Create(client).VerifyAsync(WidgetToken, IpAddress, TestContext.Current.CancellationToken);

        Assert.Equal(AuthErrors.TurnstileUnavailable, result);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Verify_RejectsMissingAndOversizeTokensLocally()
    {
        var handler = new SiteverifyHandler((_, _) => throw new InvalidOperationException());
        using var client = new HttpClient(handler);
        var checker = Create(client);
        var cancellationToken = TestContext.Current.CancellationToken;

        Assert.Equal(AuthErrors.TurnstileRequired, await checker.VerifyAsync(null, IpAddress, cancellationToken));
        Assert.Equal(AuthErrors.TurnstileFailed, await checker.VerifyAsync(new string('t', 2049), IpAddress, cancellationToken));
        Assert.Equal(0, handler.RequestCount);
    }

    private static TurnstileLogic Create(HttpClient client, string expectedAction = "login") => new(client,
        Options.Create(new TurnstileOptions { SecretKey = Secret, AllowedHostnames = ["example.com"], ExpectedAction = expectedAction }));

    private static HttpResponseMessage Respond(string body, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new StringContent(body)
    };

    private sealed class SiteverifyHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return send(request, cancellationToken);
        }
    }
}
