using XIV.fm.Server.Api.Http;
using XIV.fm.Server.Infrastructure.LastFm;

namespace XIV.fm.Server.Tests.Api;

public sealed class LastFmApiBaseTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", true)]
    [InlineData("  ", false)]
    public void UnsetUsesTheRealProvider(string? configured, bool isDevelopment)
    {
        Assert.Equal(
            LastFmAuthorizationOptions.DefaultApiBaseUri,
            LastFmApiBase.Resolve(configured, isDevelopment));
    }

    [Fact]
    public void DevelopmentMayUseAFakeProvider()
    {
        Assert.Equal(
            new Uri("http://fake-lastfm:8080/2.0/"),
            LastFmApiBase.Resolve("http://fake-lastfm:8080/2.0/", isDevelopment: true));
    }

    [Fact]
    public void OverrideIsRejectedOutsideDevelopment()
    {
        Assert.Throws<InvalidOperationException>(
            () => LastFmApiBase.Resolve("http://fake-lastfm:8080/2.0/", isDevelopment: false));
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("ftp://fake-lastfm/2.0/")]
    [InlineData("http://fake-lastfm/2.0/?api_key=x")]
    public void InvalidOverrideIsRejected(string configured)
    {
        Assert.Throws<InvalidOperationException>(() => LastFmApiBase.Resolve(configured, isDevelopment: true));
    }
}
