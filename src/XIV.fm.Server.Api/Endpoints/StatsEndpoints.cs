using System.Globalization;
using System.Text;
using XIV.fm.Server.Api.Http;
using XIV.fm.Server.Infrastructure.Stats;

namespace XIV.fm.Server.Api.Endpoints;

/// <summary>
/// The owner's private stats page. It answers only on the API's Unix socket, which only the host and its
/// tailnet-only Tailscale Serve handler can reach; through Caddy it does not exist.
/// </summary>
public static class StatsEndpoints
{
    public const string PagePath = "/internal/stats";
    public const string JsonPath = "/internal/stats.json";

    // The owner reads the page in São Paulo time (GMT-3, no daylight saving); fall back to a fixed offset.
    private static readonly TimeZoneInfo OwnerTimeZone = FindOwnerTimeZone();

    public static void MapStatsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(PagePath, PageAsync).ExcludeFromDescription();
        endpoints.MapGet(JsonPath, JsonAsync).ExcludeFromDescription();
    }

    private static async Task PageAsync(HttpContext context, CancellationToken cancellationToken)
    {
        if (await ReadAsync(context, cancellationToken).ConfigureAwait(false) is not { } stats)
            return;

        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Content-Security-Policy"] =
            "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        await context.Response.WriteAsync(Render(stats), cancellationToken).ConfigureAwait(false);
    }

    private static async Task JsonAsync(HttpContext context, CancellationToken cancellationToken)
    {
        if (await ReadAsync(context, cancellationToken).ConfigureAwait(false) is not { } stats)
            return;

        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsJsonAsync(stats, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<ServerStats?> ReadAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var reader = context.RequestServices.GetService<ServerStatsReader>();
        // Unix socket connections have no local IP address; every TCP connection, including Caddy's, has one.
        // (Forwarded headers can fill in the remote address, but never the local one.)
        var overUnixSocket = context.Connection.LocalIpAddress is null;
        if (!overUnixSocket || reader is null)
        {
            await ApiErrorWriter.WriteAsync(
                context,
                StatusCodes.Status404NotFound,
                "route_not_found",
                "The requested route does not exist.",
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return null;
        }

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    private static TimeZoneInfo FindOwnerTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("GMT-3", TimeSpan.FromHours(-3), "GMT-3", "GMT-3");
        }
    }

    private static string Render(ServerStats stats)
    {
        var tiles = new (string Label, int Value, string Note)[]
        {
            ("Players online", stats.PlayersOnline, $"{stats.DevicesOnline} device{(stats.DevicesOnline == 1 ? "" : "s")}"),
            ("Playing music now", stats.PlayingNow, "of players online"),
            ("Active today", stats.ActiveLast24Hours, "last 24 hours, approximate"),
            ("Active this week", stats.ActiveLast7Days, "last 7 days, approximate"),
            ("Linked accounts", stats.LinkedAccounts, $"+{stats.NewAccountsLast24Hours} today · +{stats.NewAccountsLast7Days} this week"),
            ("Relays", stats.ActiveRelays, "active"),
        };
        var html = new StringBuilder();
        html.Append("""
            <!doctype html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta http-equiv="refresh" content="30">
            <title>XIV.fm stats</title>
            <style>
              body { margin: 0; padding: 28px; background: #141414; color: #e8e6e1; font: 15px/1.4 "Segoe UI", system-ui, sans-serif; }
              h1 { margin: 0 0 4px; font-size: 20px; color: #deba73; }
              p { margin: 0 0 22px; color: #8f9196; font-size: 13px; }
              .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(200px, 1fr)); gap: 14px; max-width: 900px; }
              .tile { background: #2b2b2b; border: 1px solid #3f3f42; border-radius: 8px; padding: 14px 16px; }
              .label { color: #b8bdc7; font-size: 13px; }
              .value { font-size: 34px; font-weight: 700; margin: 2px 0; }
              .note { color: #8f9196; font-size: 12px; }
            </style>
            </head>
            <body>
            <h1>XIV.fm</h1>
            """);
        var local = TimeZoneInfo.ConvertTime(stats.GeneratedAt, OwnerTimeZone);
        html.Append(CultureInfo.InvariantCulture, $"<p>Updated {local:yyyy-MM-dd HH:mm:ss} (GMT-3) · refreshes every 30 seconds</p>\n<div class=\"grid\">\n");
        foreach (var (label, value, note) in tiles)
        {
            html.Append(CultureInfo.InvariantCulture,
                $"<div class=\"tile\"><div class=\"label\">{label}</div><div class=\"value\">{value}</div><div class=\"note\">{note}</div></div>\n");
        }

        html.Append("</div>\n</body>\n</html>\n");
        return html.ToString();
    }
}
