namespace XIV.fm.Plugin.Core.Overlay;

/// <summary>
/// Allows only HTTPS Ko-fi pages as the developer card's support link.
/// </summary>
public static class SupportLinkPolicy
{
    public static bool IsAllowed(Uri? uri)
    {
        if (uri is null ||
            !uri.IsAbsoluteUri ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) ||
            uri.UserInfo.Length != 0 ||
            (!uri.IsDefaultPort && uri.Port != 443) ||
            uri.AbsolutePath.Length <= 1)
        {
            return false;
        }

        var host = uri.IdnHost.TrimEnd('.');
        return string.Equals(host, "ko-fi.com", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(host, "www.ko-fi.com", StringComparison.OrdinalIgnoreCase);
    }
}
