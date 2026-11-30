using XIV.fm.Server.Infrastructure.LastFm;

namespace XIV.fm.Server.Api.Http;

/// <summary>
/// Resolves the Last.fm API origin. Production always uses the real provider; Development may point at a
/// local fake provider so load and integration tests never send traffic to Last.fm.
/// </summary>
public static class LastFmApiBase
{
    public const string ConfigurationKey = "XIVFM_LASTFM_API_BASE_URL";

    public static Uri Resolve(string? configured, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(configured))
            return LastFmAuthorizationOptions.DefaultApiBaseUri;
        if (!isDevelopment)
            throw new InvalidOperationException($"{ConfigurationKey} is allowed only in Development.");
        if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException($"{ConfigurationKey} must be an HTTP or HTTPS URL without a query.");
        }

        return uri;
    }
}
