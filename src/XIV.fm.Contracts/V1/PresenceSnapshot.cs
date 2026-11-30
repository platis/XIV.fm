namespace XIV.fm.Contracts.V1;

/// <param name="SupportUrl">Set only on the developer's card, which the plugin draws gold and links here.</param>
public sealed record PresenceEntry(
    CharacterIdentity Character,
    ListeningState Listening,
    Uri? SupportUrl = null);

public sealed record PresenceSnapshot(
    LocationScope Location,
    DateTimeOffset GeneratedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<PresenceEntry> Entries);

/// <summary>
/// Carries a shared snapshot, or only its version when the client's known version is current.
/// </summary>
public sealed record SnapshotResult(
    string Version,
    PresenceSnapshot? Snapshot);
