using System.Net;

namespace XIV.fm.Plugin.Core.Overlay;

/// <summary>
/// Allows artwork only from Last.fm's image servers over HTTPS, so cards never make the game client contact
/// any other host. Provider-specific permission remains a separate server-side requirement.
/// </summary>
public static class ArtworkUriPolicy
{
    // Last.fm's image servers; the API currently returns lastfm-img.freetls.fastly.net.
    private static readonly string[] LastFmImageHosts = ["lastfm-img.freetls.fastly.net", "lastfm.freetls.fastly.net"];

    public static bool IsAllowed(Uri? uri)
    {
        if (uri is null ||
            !uri.IsAbsoluteUri ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) ||
            uri.UserInfo.Length != 0 ||
            uri.Fragment.Length != 0 ||
            (!uri.IsDefaultPort && uri.Port != 443))
        {
            return false;
        }

        var host = uri.IdnHost.TrimEnd('.');
        if (host.Length == 0 ||
            string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) ||
            !host.Contains('.'))
        {
            return false;
        }

        return !IPAddress.TryParse(host, out _) &&
            LastFmImageHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
    }
}
