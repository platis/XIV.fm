using XIV.fm.Plugin.Core.Overlay;

namespace XIV.fm.Plugin.Core.Tests.Overlay;

public sealed class ArtworkUriPolicyTests
{
    [Theory]
    [InlineData("https://lastfm.freetls.fastly.net/cover.jpg", true)]
    [InlineData("https://lastfm.freetls.fastly.net:443/cover.webp?size=large", true)]
    [InlineData("http://lastfm.freetls.fastly.net/cover.jpg", false)]
    [InlineData("https://lastfm-img.freetls.fastly.net/i/u/300x300/cover.jpg", true)]
    [InlineData("https://cdn.example.com/cover.jpg", false)]
    [InlineData("https://lastfm.freetls.fastly.net.example.com/cover.jpg", false)]
    [InlineData("https://localhost/cover.jpg", false)]
    [InlineData("https://127.0.0.1/cover.jpg", false)]
    [InlineData("https://host.local/cover.jpg", false)]
    [InlineData("https://lastfm.freetls.fastly.net:8443/cover.jpg", false)]
    [InlineData("https://user@lastfm.freetls.fastly.net/cover.jpg", false)]
    [InlineData("https://lastfm.freetls.fastly.net/cover.jpg#fragment", false)]
    public void AllowsOnlyLastFmHttpsArtworkLocations(string value, bool expected)
    {
        Assert.Equal(expected, ArtworkUriPolicy.IsAllowed(new Uri(value)));
    }
}
