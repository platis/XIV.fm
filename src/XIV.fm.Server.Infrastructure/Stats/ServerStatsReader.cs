using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using XIV.fm.Server.Infrastructure.Persistence;

namespace XIV.fm.Server.Infrastructure.Stats;

/// <summary>Usage counts for the owner's private stats page. Counts only; no names, characters or tracks.</summary>
public sealed record ServerStats(
    DateTimeOffset GeneratedAt,
    int PlayersOnline,
    int DevicesOnline,
    int PlayingNow,
    int ActiveLast24Hours,
    int ActiveLast7Days,
    int LinkedAccounts,
    int NewAccountsLast24Hours,
    int NewAccountsLast7Days,
    int ActiveRelays);

public sealed class ServerStatsReader
{
    private const string PresencePattern = "xivfm:presence:installation:*";
    private const int MaximumPresenceKeys = 20_000;

    private readonly IDbContextFactory<XivFmDbContext> contextFactory;
    private readonly IConnectionMultiplexer redis;
    private readonly TimeProvider timeProvider;

    public ServerStatsReader(
        IDbContextFactory<XivFmDbContext> contextFactory,
        IConnectionMultiplexer redis,
        TimeProvider timeProvider)
    {
        this.contextFactory = contextFactory;
        this.redis = redis;
        this.timeProvider = timeProvider;
    }

    public async ValueTask<ServerStats> ReadAsync(CancellationToken cancellationToken)
    {
        var now = this.timeProvider.GetUtcNow();
        var (devices, accounts) = await this.ReadOnlineAsync(cancellationToken).ConfigureAwait(false);
        var playing = await this.CountPlayingAsync(accounts, cancellationToken).ConfigureAwait(false);

        await using var context = await this.contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var dayAgo = now.AddDays(-1);
        var weekAgo = now.AddDays(-7);
        // Last use is recorded at most every six hours, so "active" counts are approximate.
        var activeDay = await CountActiveAsync(context, dayAgo, cancellationToken).ConfigureAwait(false);
        var activeWeek = await CountActiveAsync(context, weekAgo, cancellationToken).ConfigureAwait(false);
        return new ServerStats(
            now,
            accounts.Count,
            devices,
            playing,
            activeDay,
            activeWeek,
            await context.LastFmAccounts.CountAsync(cancellationToken).ConfigureAwait(false),
            await context.LastFmAccounts.CountAsync(account => account.CreatedAt > dayAgo, cancellationToken).ConfigureAwait(false),
            await context.LastFmAccounts.CountAsync(account => account.CreatedAt > weekAgo, cancellationToken).ConfigureAwait(false),
            await context.Relays.CountAsync(relay => relay.DeletedAt == null, cancellationToken).ConfigureAwait(false));
    }

    private static Task<int> CountActiveAsync(XivFmDbContext context, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.InstallationCredentials
            .Where(installation => installation.RevokedAt == null && installation.AccountId != null && installation.LastUsedAt > since)
            .Select(installation => installation.AccountId)
            .Distinct()
            .CountAsync(cancellationToken);

    // Presence records expire about a minute after a plugin's last sync, so live keys are the players online.
    private async ValueTask<(int Devices, HashSet<Guid> Accounts)> ReadOnlineAsync(CancellationToken cancellationToken)
    {
        var accounts = new HashSet<Guid>();
        var keys = new List<RedisKey>();
        foreach (var endpoint in this.redis.GetEndPoints())
        {
            var server = this.redis.GetServer(endpoint);
            if (server.IsReplica)
                continue;
            await foreach (var key in server.KeysAsync(pattern: PresencePattern, pageSize: 500).WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                keys.Add(key);
                if (keys.Count >= MaximumPresenceKeys)
                    break;
            }
        }

        if (keys.Count == 0)
            return (0, accounts);

        var values = await this.redis.GetDatabase().StringGetAsync(keys.ToArray()).WaitAsync(cancellationToken).ConfigureAwait(false);
        var devices = 0;
        foreach (var value in values)
        {
            if (value.IsNullOrEmpty)
                continue;
            devices++;
            using var document = JsonDocument.Parse((string)value!);
            if (document.RootElement.TryGetProperty("accountId", out var accountId) &&
                accountId.ValueKind == JsonValueKind.String &&
                accountId.TryGetGuid(out var parsed))
            {
                accounts.Add(parsed);
            }
        }

        return (devices, accounts);
    }

    private async ValueTask<int> CountPlayingAsync(HashSet<Guid> accounts, CancellationToken cancellationToken)
    {
        if (accounts.Count == 0)
            return 0;

        var keys = accounts.Select(account => (RedisKey)$"xivfm:listening:account:{account:D}").ToArray();
        var values = await this.redis.GetDatabase().StringGetAsync(keys).WaitAsync(cancellationToken).ConfigureAwait(false);
        var playing = 0;
        foreach (var value in values)
        {
            if (value.IsNullOrEmpty)
                continue;
            using var document = JsonDocument.Parse((string)value!);
            // ListeningObservationStatus.Playing is stored as 0.
            if (document.RootElement.TryGetProperty("status", out var status) &&
                status.ValueKind == JsonValueKind.Number &&
                status.GetInt32() == 0)
            {
                playing++;
            }
        }

        return playing;
    }
}
