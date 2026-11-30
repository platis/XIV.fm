using System.Net;

namespace XIV.fm.Server.Tests.Api;

public sealed class StatsEndpointTests
{
    // The stats page answers only on the private Unix socket; over TCP, which Caddy uses, it must not exist.
    [Theory]
    [InlineData("/internal/stats")]
    [InlineData("/internal/stats.json")]
    public async Task StatsAreNotReachableOverTheNetworkListener(string path)
    {
        await using var factory = new ServerApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
