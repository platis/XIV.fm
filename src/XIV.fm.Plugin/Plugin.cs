using System.Diagnostics;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using XIV.fm.Contracts.V1;
using XIV.fm.Plugin.Adapters;
using XIV.fm.Plugin.Core.Overlay;
using XIV.fm.Plugin.Core.Policy;
using XIV.fm.Plugin.Core.Presence;
using XIV.fm.Plugin.Development;
using XIV.fm.Plugin.Network;
using XIV.fm.Plugin.UI;

namespace XIV.fm.Plugin;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/xivfm";

    private readonly WindowSystem windowSystem = new("XIV.fm");
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commandManager;
    private readonly IChatGui chatGui;
    private readonly ICondition condition;
    private readonly PluginConfiguration configuration;
    private readonly OverlayDtrBarController overlayDtrBarController;
    private readonly OverlayStateStore stateStore;
    private readonly AlbumArtworkCache artworkCache;
    private readonly AlbumArtworkCoordinator artworkCoordinator;
    private readonly NameplateCardRenderer cardRenderer;
    private readonly DevelopmentOverlayCoordinator developmentCoordinator;
    private readonly ServerSyncCoordinator serverSyncCoordinator;
    private readonly AccountLinkCoordinator accountLinkCoordinator;
    private readonly AccountDisconnectCoordinator accountDisconnectCoordinator;
    private readonly RelayCoordinator relayCoordinator;
    private readonly DeviceCoordinator deviceCoordinator;
    private readonly SettingsWindow settingsWindow;
    private readonly OnboardingWindow onboardingWindow;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IChatGui chatGui,
        IClientState clientState,
        IObjectTable objectTable,
        IGameGui gameGui,
        IDtrBar dtrBar,
        ITextureProvider textureProvider,
        IFramework framework,
        ICondition condition,
        IKeyState keyState)
    {
        this.pluginInterface = pluginInterface;
        this.commandManager = commandManager;
        this.chatGui = chatGui;
        this.condition = condition;
        this.configuration = pluginInterface.GetPluginConfig() as PluginConfiguration ?? new PluginConfiguration();
        var serverConfigurationChanged = this.configuration.Migrate();
        if (string.IsNullOrWhiteSpace(this.configuration.ServerBaseUrl) ||
            string.Equals(
                this.configuration.ServerBaseUrl,
                PluginConfiguration.LegacyPublicServerBaseUrl,
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                this.configuration.ServerBaseUrl.Trim().TrimEnd('/'),
                PluginConfiguration.LegacyPublicNginxBaseUrl,
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                this.configuration.ServerBaseUrl.Trim().TrimEnd('/'),
                PluginConfiguration.LegacyPublicFunnelBaseUrl,
                StringComparison.OrdinalIgnoreCase))
        {
            this.configuration.ServerBaseUrl = PluginConfiguration.DefaultPublicServerBaseUrl;
            serverConfigurationChanged = true;
        }
        this.configuration.InstallationCredential ??= string.Empty;
        this.configuration.PendingLinkCredential ??= string.Empty;
        this.configuration.PendingLinkAuthorizationUrl ??= string.Empty;
        this.configuration.DeveloperInstallationCredential ??= string.Empty;
        if (PluginConfiguration.IsHostedPublicServer(this.configuration.DeveloperServerBaseUrl))
        {
            if (this.configuration.DeveloperInstallationCredential.Length >= 32)
                this.configuration.InstallationCredential = this.configuration.DeveloperInstallationCredential;

            this.configuration.DeveloperServerEnabled = false;
            this.configuration.DeveloperServerBaseUrl = PluginConfiguration.DefaultDeveloperServerBaseUrl;
            this.configuration.DeveloperInstallationCredential = string.Empty;
            serverConfigurationChanged = true;
        }
        else if (string.IsNullOrWhiteSpace(this.configuration.DeveloperServerBaseUrl))
        {
            this.configuration.DeveloperServerBaseUrl = PluginConfiguration.DefaultDeveloperServerBaseUrl;
            serverConfigurationChanged = true;
        }
        this.configuration.SelectedRelayIds ??= [];
        this.configuration.SelectedRelayIds = RelaySelection.Normalize(this.configuration.SelectedRelayIds).ToList();
        if (this.configuration.Visibility == VisibilityMode.Custom && this.configuration.SelectedRelayIds.Count == 0)
            this.configuration.Visibility = VisibilityMode.Private;
        this.configuration.RemoteCardDistanceYalms = this.configuration.NormalizedRemoteCardDistanceYalms;
        this.configuration.CardOpacityPercent = this.configuration.NormalizedOwnCardOpacityPercent;
        this.configuration.OtherCardOpacityPercent = this.configuration.NormalizedOtherCardOpacityPercent;
        this.configuration.HiddenPlayers = HiddenPlayers.Normalize(this.configuration.HiddenPlayers);
        this.configuration.OwnCardSizePercent = this.configuration.NormalizedOwnCardSizePercent;
        this.configuration.OtherCardSizePercent = this.configuration.NormalizedOtherCardSizePercent;
        if (serverConfigurationChanged)
            this.pluginInterface.SavePluginConfig(this.configuration);

        this.overlayDtrBarController = new OverlayDtrBarController(
            dtrBar,
            () => this.configuration.ShowPlaceholderCards,
            this.ToggleOverlay,
            this.OpenSettings);
        this.stateStore = new OverlayStateStore();
        this.artworkCache = new AlbumArtworkCache(textureProvider);
        var nearbyArtwork = new NearbyArtworkTracker();
        this.artworkCoordinator = new AlbumArtworkCoordinator(
            framework,
            this.stateStore,
            this.artworkCache,
            nearbyArtwork,
            () => this.CurrentDutyPolicy);
        CardFont.Initialize(this.pluginInterface.UiBuilder);
        this.cardRenderer = new NameplateCardRenderer(
            objectTable,
            gameGui,
            this.stateStore,
            this.artworkCache,
            nearbyArtwork,
            () => this.configuration.ShowPlaceholderCards && this.CurrentDutyPolicy.AllowsOverlay,
            () => this.configuration.ShowOwnListeningCard,
            () => this.configuration.ShowOtherListeningCards,
            () => this.configuration.NormalizedRemoteCardDistanceYalms,
            () => CardAppearance.ToOpacity(this.configuration.NormalizedOwnCardOpacityPercent),
            () => CardAppearance.ToOpacity(this.configuration.NormalizedOtherCardOpacityPercent),
            () => this.configuration.OutlineCardText,
            () => CardAppearance.ToScale(this.configuration.NormalizedOwnCardSizePercent),
            () => CardAppearance.ToScale(this.configuration.NormalizedOtherCardSizePercent),
            () => keyState[VirtualKey.MENU],
            this.OpenTrackLink,
            this.OpenSupportLink,
            this.HidePlayer);
        DevelopmentOverlayCoordinator? overlayCoordinator = null;
        this.serverSyncCoordinator = new ServerSyncCoordinator(
            framework,
            clientState,
            objectTable,
            new ServerSyncApiClient(),
            () => this.CurrentDutyPolicy,
            () => this.GetSyncSettings(),
            this.GetVisibilitySelection,
            () => overlayCoordinator?.RequestCapture(),
            this.RefreshRejectedRelayMemberships,
            typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0.0.0.0");
        this.developmentCoordinator = new DevelopmentOverlayCoordinator(
            framework,
            clientState,
            objectTable,
            this.stateStore,
            (character, now) => this.HasInstallationCredential
                ? OverlayCard.LocalListening(
                    character,
                    this.serverSyncCoordinator.OwnListening,
                    now,
                    this.serverSyncCoordinator.OwnSupportUrl)
                : null,
            now => this.serverSyncCoordinator.GetRemoteCards(now)
                .Where(card => !HiddenPlayers.IsHidden(this.configuration.HiddenPlayers, card.Character)),
            () => this.configuration.DeveloperMockRemoteCards,
            () => this.CurrentDutyPolicy.IsInDuty);
        overlayCoordinator = this.developmentCoordinator;
        this.accountLinkCoordinator = new AccountLinkCoordinator(
            framework,
            new ServerSyncApiClient(),
            () => this.CurrentDutyPolicy,
            () => new AccountLinkSettings(this.GetServerBaseUri(), this.GetPendingLink()),
            this.SavePendingLink,
            this.CompleteAccountLink,
            this.ClearPendingLink,
            this.TryOpenAuthorizationLink,
            typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0.0.0.0");
        this.accountDisconnectCoordinator = new AccountDisconnectCoordinator(
            framework,
            new ServerSyncApiClient(),
            () => this.CurrentDutyPolicy,
            () => this.GetSyncSettings(),
            this.CompleteAccountDisconnect,
            typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0.0.0.0");
        this.relayCoordinator = new RelayCoordinator(
            framework,
            new ServerSyncApiClient(),
            () => this.CurrentDutyPolicy,
            () => this.GetSyncSettings(),
            this.ReconcileRelaySelections,
            typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0.0.0.0");
        this.deviceCoordinator = new DeviceCoordinator(
            framework,
            new ServerSyncApiClient(),
            () => this.CurrentDutyPolicy,
            () => this.GetSyncSettings(),
            typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0.0.0.0");
        this.settingsWindow = new SettingsWindow(
            this.configuration,
            this.SaveConfiguration,
            this.TryStartAccountLink,
            this.accountLinkCoordinator.CancelPending,
            this.TryDisconnectAccount,
            this.OpenCurrentLastFmPage,
            this.TryOpenAuthorizationLink,
            this.serverSyncCoordinator.RequestImmediateSync,
            () => this.HasInstallationCredential,
            () => this.CurrentDutyPolicy,
            () => this.accountLinkCoordinator.State,
            () => this.accountDisconnectCoordinator.State,
            () => this.serverSyncCoordinator.State,
            () => this.stateStore.Current,
            () => this.cardRenderer.Diagnostics,
            this.relayCoordinator,
            () => this.serverSyncCoordinator.OwnListening,
            this.RelinkAccount,
            this.artworkCache,
            this.UnhidePlayer,
            this.TryDeleteAccount,
            this.deviceCoordinator);
        this.onboardingWindow = new OnboardingWindow(
            this.TryStartAccountLink,
            this.OpenSettings,
            this.OpenGitHub,
            this.CompleteOnboarding,
            () => this.HasInstallationCredential,
            () => this.CurrentDutyPolicy);
        this.windowSystem.AddWindow(this.settingsWindow);
        this.windowSystem.AddWindow(this.onboardingWindow);
        if (!this.configuration.HasSeenAccountOnboarding)
            this.onboardingWindow.IsOpen = true;

        this.commandManager.AddHandler(CommandName, new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Open XIV.fm settings. Controls: /xivfm link, /xivfm toggle, /xivfm lastfm, /xivfm visibility <private|public>, /xivfm range <1-20>, /xivfm status, /xivfm dev.",
        });
        this.pluginInterface.UiBuilder.Draw += this.windowSystem.Draw;
        this.pluginInterface.UiBuilder.Draw += this.cardRenderer.Draw;
        this.pluginInterface.UiBuilder.OpenConfigUi += this.OpenSettings;
    }

    public void Dispose()
    {
        this.pluginInterface.UiBuilder.OpenConfigUi -= this.OpenSettings;
        this.pluginInterface.UiBuilder.Draw -= this.cardRenderer.Draw;
        this.pluginInterface.UiBuilder.Draw -= this.windowSystem.Draw;
        this.windowSystem.RemoveAllWindows();
        CardFont.Dispose();
        this.commandManager.RemoveHandler(CommandName);
        this.overlayDtrBarController.Dispose();
        this.artworkCoordinator.Dispose();
        this.artworkCache.Dispose();
        this.accountLinkCoordinator.Dispose();
        this.accountDisconnectCoordinator.Dispose();
        this.relayCoordinator.Dispose();
        this.deviceCoordinator.Dispose();
        this.serverSyncCoordinator.Dispose();
        this.developmentCoordinator.Dispose();
    }

    private void OnCommand(string command, string arguments)
    {
        var parts = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            this.OpenSettings();
            return;
        }

        switch (parts[0].ToLowerInvariant())
        {
            case "link":
                var linkError = this.TryStartAccountLink();
                if (linkError is null)
                    this.chatGui.Print("Creating a Last.fm connection link…", "XIV.fm");
                else
                    this.chatGui.PrintError(linkError, "XIV.fm");
                this.OpenSettings();
                break;

            case "settings":
                this.OpenSettings();
                break;

            case "toggle":
                this.ToggleOverlay();
                this.PrintStatus();
                break;

            case "lastfm":
                this.OpenCurrentLastFmPage();
                break;

            case "visibility" when parts.Length == 2 &&
                Enum.TryParse<VisibilityMode>(parts[1], ignoreCase: true, out var visibility) &&
                visibility is VisibilityMode.Private or VisibilityMode.Public:
                this.configuration.Visibility = visibility;
                this.SaveConfiguration();
                this.serverSyncCoordinator.RequestImmediateSync();
                this.PrintStatus();
                break;

            case "mock" when this.settingsWindow.DiagnosticsVisible:
                this.configuration.DeveloperMockRemoteCards = !this.configuration.DeveloperMockRemoteCards;
                this.SaveConfiguration();
                this.PrintStatus();
                break;

            case "range" when parts.Length == 2 && int.TryParse(parts[1], out var requestedDistance):
                this.configuration.RemoteCardDistanceYalms = OverlayVisibility.NormalizeRemoteDistance(requestedDistance);
                this.SaveConfiguration();
                this.PrintStatus();
                break;

            case "status":
                this.PrintStatus();
                break;

            case "dev":
                this.settingsWindow.DiagnosticsVisible = true;
                this.OpenSettings();
                this.chatGui.Print("Developer diagnostics are visible for this session.", "XIV.fm");
                break;

            default:
                this.chatGui.PrintError(
                    "Usage: /xivfm, /xivfm link, /xivfm toggle, /xivfm lastfm, /xivfm visibility <private|public>, /xivfm mock, /xivfm range <1-20>, /xivfm status, or /xivfm dev.",
                    "XIV.fm");
                break;
        }
    }

    private DutyParticipationPolicy CurrentDutyPolicy => new(DalamudDutyState.IsInDuty(this.condition));

    private void OpenSettings()
    {
        this.onboardingWindow.Complete();
        this.settingsWindow.IsOpen = true;
        if (this.HasInstallationCredential)
        {
            this.relayCoordinator.EnsureLoaded();
            this.deviceCoordinator.Refresh();
        }
    }

    private void OpenGitHub() => Util.OpenLink("https://github.com/platis/XIV.fm");

    private string? TryOpenAuthorizationLink(Uri authorizationUri)
    {
        if (authorizationUri.Scheme != Uri.UriSchemeHttps)
            return "The Last.fm authorization link is invalid. Copy the link and open it manually.";

        try
        {
            using var browser = Process.Start(new ProcessStartInfo
            {
                FileName = authorizationUri.AbsoluteUri,
                UseShellExecute = true,
            });
            if (browser is not null)
                return null;
        }
        catch
        {
            // Dalamud's browser helper handles environments where shell execution is unavailable.
        }

        try
        {
            Util.OpenLink(authorizationUri.AbsoluteUri);
            return null;
        }
        catch
        {
            return "Your default browser could not be opened. Copy the connection link and open it manually.";
        }
    }

    private void CompleteOnboarding()
    {
        if (this.configuration.HasSeenAccountOnboarding)
            return;

        this.configuration.HasSeenAccountOnboarding = true;
        this.SaveConfiguration();
    }

    private void ToggleOverlay()
    {
        this.configuration.ShowPlaceholderCards = !this.configuration.ShowPlaceholderCards;
        this.SaveConfiguration();
    }

    private string? TryDeleteAccount() => this.TryDisconnectAccount(deleteAccount: true);

    private string? TryDisconnectAccount() => this.TryDisconnectAccount(deleteAccount: false);

    private string? TryDisconnectAccount(bool deleteAccount)
    {
        if (!this.accountDisconnectCoordinator.TryStart(deleteAccount, out var error))
            return error ?? "Last.fm could not be disconnected.";

        this.serverSyncCoordinator.SuspendForAccountDisconnect();
        return null;
    }

    /// <summary>
    /// Replaces a link the server no longer accepts. The rejected credential cannot be revoked remotely.
    /// </summary>
    private string? RelinkAccount()
    {
        this.CompleteAccountDisconnect(accountDeleted: false);
        return this.TryStartAccountLink();
    }

    private string? TryStartAccountLink()
    {
        if (this.HasInstallationCredential)
            return "A Last.fm account is already linked.";
        if (!this.TryGetServerBaseUri(out _))
            return "The configured XIV.fm server URL is invalid.";
        return this.accountLinkCoordinator.TryStart(out var error)
            ? null
            : error ?? "Account linking could not start.";
    }

    private void SaveConfiguration()
    {
        this.pluginInterface.SavePluginConfig(this.configuration);
        this.overlayDtrBarController.Refresh();
    }

    private void HidePlayer(Core.Overlay.CharacterIdentity character, string homeWorldName)
    {
        if (!HiddenPlayers.TryAdd(this.configuration.HiddenPlayers, character, homeWorldName))
        {
            this.chatGui.PrintError($"You can hide up to {HiddenPlayers.Maximum} players.", "XIV.fm");
            return;
        }

        this.SaveConfiguration();
        this.developmentCoordinator.RequestCapture();
        this.chatGui.Print(
            $"Hid {this.configuration.HiddenPlayers[^1]}’s card. Show it again in Privacy settings.",
            "XIV.fm");
    }

    private void UnhidePlayer(HiddenPlayer player)
    {
        if (!this.configuration.HiddenPlayers.Remove(player))
            return;

        this.SaveConfiguration();
        this.developmentCoordinator.RequestCapture();
    }

    private void OpenCurrentLastFmPage()
    {
        var trackUrl = this.serverSyncCoordinator.OwnListening.Track?.TrackUrl;
        if (LastFmLinkPolicy.IsAllowed(trackUrl))
        {
            this.OpenTrackLink(trackUrl!);
            return;
        }

        if (!string.IsNullOrWhiteSpace(this.configuration.LinkedLastFmAccountName))
        {
            Util.OpenLink(
                $"https://www.last.fm/user/{Uri.EscapeDataString(this.configuration.LinkedLastFmAccountName)}");
            return;
        }

        this.chatGui.PrintError("No linked Last.fm page is available yet.", "XIV.fm");
    }

    private void OpenTrackLink(Uri trackUrl)
    {
        if (!LastFmLinkPolicy.IsAllowed(trackUrl))
            return;

        if (this.TryOpenAuthorizationLink(trackUrl) is not null)
            this.chatGui.PrintError("The Last.fm track could not be opened in your default browser.", "XIV.fm");
    }

    private void OpenSupportLink(Uri supportUrl)
    {
        if (!SupportLinkPolicy.IsAllowed(supportUrl))
            return;

        if (this.TryOpenAuthorizationLink(supportUrl) is not null)
            this.chatGui.PrintError("The Ko-fi page could not be opened in your default browser.", "XIV.fm");
    }

    private bool HasInstallationCredential => this.GetSyncSettings().InstallationCredential.Length >= 32;

    private ServerSyncSettings GetSyncSettings()
    {
        if (this.configuration.DeveloperServerEnabled)
        {
            return new ServerSyncSettings(
                true,
                this.configuration.DeveloperServerBaseUrl,
                this.configuration.DeveloperInstallationCredential);
        }

        return new ServerSyncSettings(
            !string.IsNullOrEmpty(this.configuration.InstallationCredential),
            this.configuration.ServerBaseUrl,
            this.configuration.InstallationCredential);
    }

    private VisibilitySelection GetVisibilitySelection()
    {
        if (this.configuration.Visibility != VisibilityMode.Custom)
            return new VisibilitySelection(this.configuration.Visibility, []);

        var relayIds = RelaySelection.Normalize(this.configuration.SelectedRelayIds);
        return relayIds.IsEmpty
            ? new VisibilitySelection(VisibilityMode.Private, [])
            : new VisibilitySelection(VisibilityMode.Custom, relayIds);
    }

    private void RefreshRejectedRelayMemberships()
    {
        // If another Relay action is running, the next rejected sync requests this again.
        _ = this.relayCoordinator.TryRefreshMemberships();
    }

    private void ReconcileRelaySelections(
        IReadOnlyCollection<Guid> joinedRelayIds,
        Guid? autoSelectedRelayId,
        bool afterRejection)
    {
        var joined = joinedRelayIds.ToHashSet();
        var previousRelayIds = this.configuration.SelectedRelayIds;
        var previousVisibility = this.configuration.Visibility;
        var relayIds = RelaySelection.Normalize(previousRelayIds)
            .Where(joined.Contains)
            .ToList();

        if (autoSelectedRelayId is Guid selectedRelayId && joined.Contains(selectedRelayId))
        {
            relayIds = RelaySelection.Select(relayIds, selectedRelayId).ToList();
            this.configuration.Visibility = VisibilityMode.Custom;
        }
        else if (relayIds.Count == 0 && this.configuration.Visibility == VisibilityMode.Custom)
        {
            this.configuration.Visibility = VisibilityMode.Private;
        }

        if (previousRelayIds.SequenceEqual(relayIds) && previousVisibility == this.configuration.Visibility)
            return;

        this.configuration.SelectedRelayIds = relayIds;
        this.SaveConfiguration();
        this.serverSyncCoordinator.RequestImmediateSync();
        var becamePrivate = previousVisibility == VisibilityMode.Custom &&
            this.configuration.Visibility == VisibilityMode.Private;
        if (!afterRejection && becamePrivate)
        {
            this.chatGui.Print("No Relay is selected, so your visibility changed to Private.", "XIV.fm");
        }
        else if (afterRejection)
        {
            this.chatGui.Print(
                this.configuration.Visibility == VisibilityMode.Private
                    ? "You are no longer in the selected Relay. Visibility changed to Private."
                    : "You are no longer in one of the selected Relays. It was removed from your audience.",
                "XIV.fm");
        }
    }

    private bool TryGetServerBaseUri(out Uri? serverBaseUri)
    {
        var baseUrl = this.configuration.DeveloperServerEnabled
            ? this.configuration.DeveloperServerBaseUrl
            : this.configuration.ServerBaseUrl;
        return ServerSyncCoordinator.TryValidateSettings(
            new ServerSyncSettings(true, baseUrl, new string('x', 32)),
            out serverBaseUri);
    }

    private Uri GetServerBaseUri() => this.TryGetServerBaseUri(out var serverBaseUri)
        ? serverBaseUri!
        : new Uri(PluginConfiguration.DefaultPublicServerBaseUrl);

    private PendingAccountLink? GetPendingLink()
    {
        if (this.configuration.PendingLinkSessionId is not Guid sessionId ||
            sessionId == Guid.Empty ||
            this.configuration.PendingLinkCredential.Length < 32 ||
            this.configuration.PendingLinkExpiresAt is not DateTimeOffset expiresAt ||
            !Uri.TryCreate(this.configuration.PendingLinkAuthorizationUrl, UriKind.Absolute, out var authorizationUri) ||
            authorizationUri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        return new PendingAccountLink(
            sessionId,
            this.configuration.PendingLinkCredential,
            expiresAt,
            authorizationUri);
    }

    private void SavePendingLink(PendingAccountLink pending)
    {
        this.configuration.PendingLinkSessionId = pending.SessionId;
        this.configuration.PendingLinkCredential = pending.Credential;
        this.configuration.PendingLinkExpiresAt = pending.ExpiresAt;
        this.configuration.PendingLinkAuthorizationUrl = pending.AuthorizationUri.AbsoluteUri;
        this.SaveConfiguration();
    }

    private void CompleteAccountLink(string credential, string accountName)
    {
        if (this.configuration.DeveloperServerEnabled)
            this.configuration.DeveloperInstallationCredential = credential;
        else
            this.configuration.InstallationCredential = credential;
        this.configuration.LinkedLastFmAccountName = accountName;
        this.ClearPendingLink(save: false);
        this.accountDisconnectCoordinator.Reset();
        this.relayCoordinator.Reset();
        this.deviceCoordinator.Reset();
        this.SaveConfiguration();
        this.relayCoordinator.EnsureLoaded();
        this.chatGui.Print($"Linked Last.fm account {accountName}.", "XIV.fm");
    }

    private void CompleteAccountDisconnect(bool accountDeleted)
    {
        if (this.configuration.DeveloperServerEnabled)
            this.configuration.DeveloperInstallationCredential = string.Empty;
        else
            this.configuration.InstallationCredential = string.Empty;
        this.configuration.LinkedLastFmAccountName = null;
        this.configuration.Visibility = VisibilityMode.Private;
        this.configuration.SelectedRelayIds.Clear();
        this.relayCoordinator.Reset();
        this.deviceCoordinator.Reset();
        this.ClearPendingLink(save: false);
        this.SaveConfiguration();
        this.serverSyncCoordinator.SuspendForAccountDisconnect();
        this.developmentCoordinator.RequestCapture();
        this.chatGui.Print(
            accountDeleted
                ? "Your XIV.fm account was deleted."
                : "Last.fm disconnected from this XIV.fm installation.",
            "XIV.fm");
    }

    private void ClearPendingLink() => this.ClearPendingLink(save: true);

    private void ClearPendingLink(bool save)
    {
        this.configuration.PendingLinkSessionId = null;
        this.configuration.PendingLinkCredential = string.Empty;
        this.configuration.PendingLinkExpiresAt = null;
        this.configuration.PendingLinkAuthorizationUrl = string.Empty;
        if (save)
            this.SaveConfiguration();
    }

    private void PrintStatus()
    {
        var cards = this.configuration.ShowPlaceholderCards ? "on" : "off";
        var ownCard = this.configuration.ShowOwnListeningCard ? "on" : "off";
        var otherCards = this.configuration.ShowOtherListeningCards ? "on" : "off";
        var mocks = this.configuration.DeveloperMockRemoteCards ? "on" : "off";
        var snapshot = this.stateStore.Current;
        var diagnostics = this.cardRenderer.Diagnostics;
        var location = snapshot.Location?.ToString() ?? "unavailable";
        var dutyPolicy = this.CurrentDutyPolicy;
        var duty = dutyPolicy.IsInDuty ? "yes" : "no";
        var participation = dutyPolicy.AllowsServerRequests ? "active" : "suspended";
        var sync = this.serverSyncCoordinator.State;
        var syncDetail = sync.Error is null ? sync.Status.ToString().ToLowerInvariant() : $"{sync.Status.ToString().ToLowerInvariant()} ({sync.Error})";
        var link = this.accountLinkCoordinator.State;
        var linkDetail = this.configuration.LinkedLastFmAccountName ??
            (link.Error is null ? link.Status.ToString().ToLowerInvariant() : $"{link.Status.ToString().ToLowerInvariant()} ({link.Error})");
        var anchorHeight = diagnostics.LocalNameplateHeightYalms is float height
            ? $"{height:F2} yalms"
            : "unavailable";
        this.chatGui.Print(
            $"Cards: {cards}; own card: {ownCard}; other cards: {otherCards}; Last.fm: {linkDetail}; visibility: {this.configuration.Visibility.ToString().ToLowerInvariant()}; opacity own/others: {this.configuration.NormalizedOwnCardOpacityPercent}%/{this.configuration.NormalizedOtherCardOpacityPercent}%; card size own/others: {this.configuration.NormalizedOwnCardSizePercent}%/{this.configuration.NormalizedOtherCardSizePercent}%; remote mocks: {mocks}; range: {this.configuration.NormalizedRemoteCardDistanceYalms} yalms; duty: {duty}; participation: {participation}; sync: {syncDetail}; snapshot: {snapshot.Cards.Length}; anchor height: {anchorHeight}; render requested/matched/in-range/projected/drawn: {diagnostics.RequestedCards}/{diagnostics.MatchedPlayers}/{diagnostics.InRangePlayers}/{diagnostics.ProjectedAnchors}/{diagnostics.RenderedCards}; {location}.",
            "XIV.fm");
    }
}
