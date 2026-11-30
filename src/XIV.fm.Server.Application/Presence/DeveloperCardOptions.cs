using XIV.fm.Server.Domain.Accounts;

namespace XIV.fm.Server.Application.Presence;

/// <summary>
/// Marks the developer's account so its card is drawn gold and links to their support page. Keyed by
/// account, not character, so it follows the developer across characters and installations.
/// </summary>
public sealed record DeveloperCardOptions(AccountId? AccountId, Uri? SupportUrl)
{
    public static DeveloperCardOptions None { get; } = new(null, null);

    public Uri? SupportUrlFor(AccountId? accountId) =>
        this.AccountId is { } developer && this.SupportUrl is not null && accountId == developer
            ? this.SupportUrl
            : null;

    /// <summary>
    /// Reads the optional settings; both must be present, and the link must be an HTTPS Ko-fi page.
    /// </summary>
    public static DeveloperCardOptions Create(string? accountId, string? supportUrl)
    {
        if (string.IsNullOrWhiteSpace(accountId) && string.IsNullOrWhiteSpace(supportUrl))
            return None;
        if (!Guid.TryParse(accountId, out var parsedAccount) || parsedAccount == Guid.Empty)
            throw new InvalidOperationException("XIVFM_DEVELOPER_ACCOUNT_ID must be an account GUID.");
        if (!IsAllowedSupportUrl(supportUrl, out var parsedUrl))
            throw new InvalidOperationException("XIVFM_DEVELOPER_SUPPORT_URL must be an https://ko-fi.com/ page.");
        return new DeveloperCardOptions(new AccountId(parsedAccount), parsedUrl);
    }

    private static bool IsAllowedSupportUrl(string? value, out Uri? uri)
    {
        uri = null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed) ||
            parsed.Scheme != Uri.UriSchemeHttps ||
            !parsed.IsDefaultPort ||
            parsed.UserInfo.Length != 0 ||
            !(string.Equals(parsed.IdnHost, "ko-fi.com", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(parsed.IdnHost, "www.ko-fi.com", StringComparison.OrdinalIgnoreCase)) ||
            parsed.AbsolutePath.Length <= 1)
        {
            return false;
        }

        uri = parsed;
        return true;
    }
}
