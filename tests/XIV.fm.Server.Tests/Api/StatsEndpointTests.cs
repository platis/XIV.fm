using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace XIV.fm.Server.Tests.Api;

public sealed class StatsEndpointTests
{
    // The stats page answers only on the private Unix socket; over TCP, which Caddy uses, it must not exist.
    [Theory]
    [InlineData("/internal/stats")]
    [InlineData("/internal/stats.json")]
    public async Task StatsAreNotReachableOverTcp(string path)
    {
        await using var factory = new ServerApiFactory();

        var context = await factory.Server.SendAsync(request =>
        {
            request.Request.Method = HttpMethods.Get;
            request.Request.Path = path;
            request.Connection.LocalIpAddress = IPAddress.Parse("172.18.0.5");
            request.Connection.RemoteIpAddress = IPAddress.Parse("172.18.0.4");
        });

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
    }
}
