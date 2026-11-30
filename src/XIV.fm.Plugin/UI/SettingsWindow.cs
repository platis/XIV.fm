using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using XIV.fm.Contracts.V1;
using XIV.fm.Plugin.Core.Overlay;
using XIV.fm.Plugin.Core.Policy;
using XIV.fm.Plugin.Core.Presence;
using XIV.fm.Plugin.Core.Sync;
using XIV.fm.Plugin.Network;
using static XIV.fm.Plugin.UI.SettingsTheme;

namespace XIV.fm.Plugin.UI;

public sealed class SettingsWindow : Window
{
    private static readonly OverlayCard SampleCard = new(
        new Core.Overlay.CharacterIdentity("Preview", 1),
        "Track title",
        "Artist name",
        IsLocal: true);

    private readonly PluginConfiguration configuration;
    private readonly Action saveConfiguration;
    private readonly Func<string?> startAccountLink;
    private readonly Action cancelAccountLink;
    private readonly Func<string?> disconnectAccount;
    private readonly Action openLastFm;
    private readonly Func<Uri, string?> openAuthorizationLink;
    private readonly Action requestSync;
    private readonly Func<bool> hasInstallationCredential;
    private readonly Func<DutyParticipationPolicy> dutyPolicy;
    private readonly Func<AccountLinkRuntimeState> linkState;
    private readonly Func<AccountDisconnectRuntimeState> disconnectState;
    private readonly Func<SyncRuntimeState> syncState;
    private readonly Func<OverlaySnapshot> overlaySnapshot;
    private readonly Func<OverlayRenderDiagnostics> renderDiagnostics;
    private readonly RelayCoordinator relayCoordinator;
    private readonly Func<ListeningState> ownListening;
    private readonly Func<string?> relinkAccount;
    private readonly AlbumArtworkCache artworkCache;
    private readonly Action<HiddenPlayer> unhidePlayer;
    private readonly Func<string?> deleteAccount;
    private readonly DeviceCoordinator deviceCoordinator;
    private readonly ListeningCardPainter previewPainter = new();
    private string? accountMessage;
    private string? relayMessage;
    private bool previewOtherPlayer;
    private bool wasLinked;
    private string newRelayName = string.Empty;
    private string invitationToken = string.Empty;
    private string renameRelayName = string.Empty;
    private Guid? renameRelayId;
    private Guid? confirmingLeaveRelayId;
    private Guid? confirmingDeleteRelayId;
    private Guid? confirmingKickMembershipId;
    private Guid? expandedRelayId;
    private Guid? pendingManagementRelayId;
    private bool confirmingDisconnect;
    private bool confirmingAccountDeletion;
    private bool loadingDeletionRelays;
    private Guid? confirmingDeviceId;

    public SettingsWindow(
        PluginConfiguration configuration,
        Action saveConfiguration,
        Func<string?> startAccountLink,
        Action cancelAccountLink,
        Func<string?> disconnectAccount,
        Action openLastFm,
        Func<Uri, string?> openAuthorizationLink,
        Action requestSync,
        Func<bool> hasInstallationCredential,
        Func<DutyParticipationPolicy> dutyPolicy,
        Func<AccountLinkRuntimeState> linkState,
        Func<AccountDisconnectRuntimeState> disconnectState,
        Func<SyncRuntimeState> syncState,
        Func<OverlaySnapshot> overlaySnapshot,
        Func<OverlayRenderDiagnostics> renderDiagnostics,
        RelayCoordinator relayCoordinator,
        Func<ListeningState> ownListening,
        Func<string?> relinkAccount,
        AlbumArtworkCache artworkCache,
        Action<HiddenPlayer> unhidePlayer,
        Func<string?> deleteAccount,
        DeviceCoordinator deviceCoordinator)
        : base("XIV.fm###XIV.fm.Settings")
    {
        this.configuration = configuration;
        this.saveConfiguration = saveConfiguration;
        this.startAccountLink = startAccountLink;
        this.cancelAccountLink = cancelAccountLink;
        this.disconnectAccount = disconnectAccount;
        this.openLastFm = openLastFm;
        this.openAuthorizationLink = openAuthorizationLink;
        this.requestSync = requestSync;
        this.hasInstallationCredential = hasInstallationCredential;
        this.dutyPolicy = dutyPolicy;
        this.linkState = linkState;
        this.disconnectState = disconnectState;
        this.syncState = syncState;
        this.overlaySnapshot = overlaySnapshot;
        this.renderDiagnostics = renderDiagnostics;
        this.relayCoordinator = relayCoordinator;
        this.ownListening = ownListening;
        this.relinkAccount = relinkAccount;
        this.artworkCache = artworkCache;
        this.unhidePlayer = unhidePlayer;
        this.deleteAccount = deleteAccount;
        this.deviceCoordinator = deviceCoordinator;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(434f, 350f),
            MaximumSize = new Vector2(672f, 602f),
        };
    }

    public bool DiagnosticsVisible { get; set; }

    public override void Draw()
    {
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(10f, 8f) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(10f, 6f) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 5f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 5f * scale);
        try
        {
            this.DrawHeader();
            ImGui.Spacing();

            if (!ImGui.BeginTabBar("XIV.fm.Settings.Tabs"))
                return;

            if (ImGui.BeginTabItem("Account"))
            {
                this.DrawAccountTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Overlay"))
            {
                this.DrawOverlayTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Privacy"))
            {
                this.DrawPrivacyTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Relays"))
            {
                this.DrawRelaysTab();
                ImGui.EndTabItem();
            }

            if (this.DiagnosticsVisible && ImGui.BeginTabItem("Diagnostics"))
            {
                this.DrawDiagnosticsTab();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }
        finally
        {
            ImGui.PopStyleVar(4);
        }
    }

    private ConnectionSummary GetConnection() => ConnectionSummary.Create(
        this.hasInstallationCredential(),
        this.configuration.LinkedLastFmAccountName,
        this.dutyPolicy().IsInDuty,
        this.syncState(),
        this.ownListening(),
        DateTimeOffset.UtcNow);

    private void DrawHeader()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var connection = this.GetConnection();
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var lineHeight = ImGui.GetTextLineHeight();
        var height = lineHeight + (20f * scale);
        var origin = ImGui.GetCursorScreenPos();
        var maximum = origin + new Vector2(width, height);
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(origin, maximum, ImGui.GetColorU32(PanelSurface), 7f * scale);
        drawList.AddRect(origin, maximum, ImGui.GetColorU32(PanelBorder), 7f * scale);
        drawList.AddText(origin + new Vector2(14f, 10f) * scale, ImGui.GetColorU32(Accent), "XIV.fm");

        var status = this.hasInstallationCredential()
            ? $"{connection.Title} · {GetVisibilityLabel(this.configuration.Visibility)}"
            : connection.Title;
        var statusX = maximum.X - (14f * scale) - ImGui.CalcTextSize(status).X;
        drawList.AddCircleFilled(
            new Vector2(statusX - (11f * scale), origin.Y + (height / 2f)),
            4f * scale,
            ImGui.GetColorU32(GetTone(connection.Tone)));
        drawList.AddText(
            new Vector2(statusX, origin.Y + (10f * scale)),
            ImGui.GetColorU32(ImGui.GetStyle().Colors[(int)ImGuiCol.Text]),
            status);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, maximum.Y + (4f * scale)));
    }

    private static string GetVisibilityLabel(VisibilityMode visibility) =>
        visibility == VisibilityMode.Custom ? "Custom Relays" : visibility.ToString();

    private void DrawAccountTab()
    {
        var duty = this.dutyPolicy();
        var state = this.linkState();
        var linked = this.hasInstallationCredential();

        DrawSectionHeader(
            "Last.fm account",
            "Connect securely in your browser. XIV.fm never sees or stores your Last.fm password.");

        if (linked != this.wasLinked)
        {
            this.wasLinked = linked;
            this.confirmingDeviceId = null;
            this.confirmingDisconnect = false;
            this.confirmingAccountDeletion = false;
            this.loadingDeletionRelays = false;
            this.accountMessage = null;
            this.relayMessage = null;
        }

        if (linked)
        {
            var disconnect = this.disconnectState();
            var connection = this.GetConnection();
            DrawStatusPanel(connection.Title, connection.Detail, GetTone(connection.Tone));
            if (connection.RequiresRelink)
            {
                this.DrawRelink(duty);
                return;
            }

            if (disconnect.Status == AccountDisconnectRuntimeStatus.Disconnecting)
            {
                DrawStatusPanel(
                    disconnect.IsAccountDeletion ? "Deleting account" : "Disconnecting",
                    disconnect.IsAccountDeletion ? "Deleting your XIV.fm account…" : "Removing this XIV.fm link…",
                    Warning);
                return;
            }

            const string profileLabel = "Open Last.fm profile";
            const string syncLabel = "Sync now";
            const string disconnectLabel = "Disconnect Last.fm";
            var actionSpacing = ImGui.GetStyle().ItemSpacing.X;
            var inlineActions = this.confirmingDisconnect || ImGui.GetContentRegionAvail().X >=
                GetButtonWidth(profileLabel) + GetButtonWidth(syncLabel) + GetButtonWidth(disconnectLabel) +
                (actionSpacing * 2f);

            if (DrawPrimaryButton(profileLabel))
                this.openLastFm();
            ImGui.SameLine();
            if (DrawSecondaryButton(syncLabel))
                this.requestSync();

            if (!this.confirmingDisconnect)
            {
                if (inlineActions)
                    ImGui.SameLine();
                else
                    ImGui.Spacing();
                AlignNextButtonRight(disconnectLabel);
                if (DrawOutlinedDangerButton(disconnectLabel))
                {
                    this.confirmingDisconnect = true;
                    this.confirmingAccountDeletion = false;
                }
            }

            ImGui.Spacing();
            if (disconnect.Status == AccountDisconnectRuntimeStatus.Failed)
            {
                DrawStatusPanel(
                    disconnect.IsAccountDeletion ? "Couldn’t delete your account" : "Couldn’t disconnect",
                    disconnect.IsAccountDeletion
                        ? "Your account may not be deleted. You can try again."
                        : "XIV.fm couldn’t remove the link. You can try again.",
                    Danger);
            }

            if (!this.confirmingDisconnect)
            {
                this.DrawDevices(duty);
                this.DrawAccountDeletion(duty);
                return;
            }

            DrawStatusPanel(
                "Disconnect Last.fm?",
                "This removes the XIV.fm link from this device. Your Last.fm account and listening history won’t be changed.",
                Warning);

            if (!duty.AllowsServerRequests)
                ImGui.BeginDisabled();
            if (DrawDangerButton("Disconnect"))
            {
                var error = this.disconnectAccount();
                this.accountMessage = error;
                if (error is null)
                    this.confirmingDisconnect = false;
            }

            if (!duty.AllowsServerRequests)
                ImGui.EndDisabled();
            ImGui.SameLine();
            if (DrawSecondaryButton("Cancel"))
                this.confirmingDisconnect = false;

            if (!duty.AllowsServerRequests)
                ImGui.TextDisabled("You can disconnect after leaving the duty.");
            if (!string.IsNullOrWhiteSpace(this.accountMessage))
                ImGui.TextWrapped(this.accountMessage);
            return;
        }

        switch (state.Status)
        {
            case AccountLinkRuntimeStatus.Starting:
                DrawStatusPanel(
                    "Preparing a secure link",
                    "Creating a short-lived browser authorization session…",
                    Warning);
                break;
            case AccountLinkRuntimeStatus.WaitingForBrowser:
                DrawStatusPanel(
                    "Waiting for Last.fm",
                    state.Error ?? "Approve XIV.fm on Last.fm. If your browser did not open automatically, use the buttons below.",
                    Warning);
                this.DrawAuthorizationActions(state);
                if (DrawSecondaryButton("Cancel and start over"))
                {
                    this.cancelAccountLink();
                    this.accountMessage = "The pending link was cleared.";
                }

                break;
            case AccountLinkRuntimeStatus.SuspendedDuty:
                DrawStatusPanel(
                    "Paused while in duty",
                    "Leave the duty before linking. XIV.fm makes no server requests while you are duty-bound.",
                    Warning);
                break;
            case AccountLinkRuntimeStatus.Failed:
                DrawStatusPanel(
                    "Couldn’t connect",
                    state.Error ?? "Account linking failed. You can try again.",
                    Danger);
                if (this.configuration.PendingLinkSessionId is not null)
                {
                    ImGui.TextDisabled("XIV.fm will keep retrying while this link session remains valid.");
                    this.DrawAuthorizationActions(state);
                    if (DrawSecondaryButton("Cancel and start over"))
                    {
                        this.cancelAccountLink();
                        this.accountMessage = "The pending link was cleared.";
                    }
                }
                else
                {
                    this.DrawLinkButton(duty);
                }

                break;
            default:
                var disconnected = this.GetConnection();
                DrawStatusPanel(disconnected.Title, disconnected.Detail, GetTone(disconnected.Tone));
                this.DrawLinkButton(duty);
                break;
        }

        if (!string.IsNullOrWhiteSpace(this.accountMessage))
        {
            ImGui.Spacing();
            DrawStatusPanel("Status", this.accountMessage, Neutral);
        }
    }

    private void DrawDevices(DutyParticipationPolicy duty)
    {
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextUnformatted("Linked devices");
        var state = this.deviceCoordinator.State;
        var allowed = duty.AllowsServerRequests && state.Status != DeviceRuntimeStatus.Loading;
        if (state.Status == DeviceRuntimeStatus.Idle && allowed)
            this.deviceCoordinator.Refresh();

        if (!string.IsNullOrWhiteSpace(state.Error))
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Danger);
            ImGui.TextWrapped(state.Error);
            ImGui.PopStyleColor();
            if (!allowed)
                ImGui.BeginDisabled();
            if (DrawSecondaryButton("Try again"))
                this.deviceCoordinator.Refresh();
            if (!allowed)
                ImGui.EndDisabled();
        }
        else if (state.Devices.IsEmpty)
        {
            ImGui.TextDisabled(duty.AllowsServerRequests ? "Loading your devices…" : "Available after you leave the duty.");
        }

        foreach (var device in state.Devices.OrderByDescending(device => device.IsCurrent))
        {
            ImGui.PushID($"Device.{device.InstallationId:D}");
            ImGui.TextUnformatted(device.IsCurrent ? "This device" : "Another device");
            ImGui.SameLine();
            ImGui.TextDisabled(device.IsCurrent
                ? $"Linked {FormatDate(device.LinkedAt)}"
                : $"Linked {FormatDate(device.LinkedAt)} · {DescribeLastUsed(device.LastUsedAt)}");
            if (!device.IsCurrent)
                this.DrawDeviceActions(device.InstallationId, allowed);
            ImGui.PopID();
        }

        ImGui.Spacing();
    }

    private void DrawDeviceActions(Guid installationId, bool allowed)
    {
        if (!allowed)
            ImGui.BeginDisabled();
        if (this.confirmingDeviceId != installationId)
        {
            if (DrawOutlinedDangerButton("Disconnect"))
                this.confirmingDeviceId = installationId;
        }
        else
        {
            ImGui.TextDisabled("That device must connect Last.fm again to use XIV.fm.");
            if (DrawDangerButton("Disconnect device"))
            {
                this.confirmingDeviceId = null;
                this.deviceCoordinator.Disconnect(installationId);
            }

            ImGui.SameLine();
            if (DrawSecondaryButton("Cancel"))
                this.confirmingDeviceId = null;
        }

        if (!allowed)
            ImGui.EndDisabled();
    }

    private static string FormatDate(DateTimeOffset timestamp) =>
        timestamp.ToLocalTime().ToString("d", CultureInfo.CurrentCulture);

    private static string DescribeLastUsed(DateTimeOffset? lastUsedAt) =>
        lastUsedAt is DateTimeOffset lastUsed ? $"last used {FormatDate(lastUsed)}" : "not used recently";

    private void DrawAccountDeletion(DutyParticipationPolicy duty)
    {
        ImGui.Separator();
        ImGui.Spacing();
        if (!this.confirmingAccountDeletion)
        {
            ImGui.TextDisabled("Delete everything XIV.fm stores about you.");
            if (DrawOutlinedDangerButton("Delete XIV.fm account"))
            {
                this.confirmingAccountDeletion = true;
                this.accountMessage = null;

                // The confirmation must list the Relays that exist now.
                this.loadingDeletionRelays = this.relayCoordinator.TryRefresh(out var refreshError);
                if (!this.loadingDeletionRelays)
                    this.accountMessage = refreshError;
            }

            return;
        }

        var relayState = this.relayCoordinator.State;
        var loading = relayState.Status is RelayRuntimeStatus.Loading or RelayRuntimeStatus.Working;
        var ready = this.loadingDeletionRelays && relayState.Status == RelayRuntimeStatus.Ready;
        var owned = relayState.Relays.Where(relay => relay.IsOwner).Select(relay => relay.Name).ToArray();
        var relayWarning = !ready
            ? string.Empty
            : owned.Length == 0
                ? " You don’t own any Relays."
                : $" These Relays are deleted for all their members: {string.Join(", ", owned)}.";
        DrawStatusPanel(
            "Delete your XIV.fm account?",
            "This disconnects every device, removes you from all Relays, and cannot be undone. " +
            $"Your Last.fm account and listening history aren’t changed.{relayWarning}",
            Danger);
        if (loading)
            ImGui.TextDisabled("Checking your Relays…");
        else if (!ready)
            ImGui.TextDisabled("Your Relays couldn’t be checked. Cancel and try again.");

        if (!duty.AllowsServerRequests || !ready)
            ImGui.BeginDisabled();
        if (DrawDangerButton("Delete permanently"))
            this.accountMessage = this.deleteAccount();
        if (!duty.AllowsServerRequests || !ready)
            ImGui.EndDisabled();
        ImGui.SameLine();
        if (DrawSecondaryButton("Cancel"))
        {
            this.confirmingAccountDeletion = false;
            this.loadingDeletionRelays = false;
            this.accountMessage = null;
        }

        if (!string.IsNullOrWhiteSpace(this.accountMessage))
            ImGui.TextWrapped(this.accountMessage);
    }

    private void DrawRelink(DutyParticipationPolicy duty)
    {
        ImGui.TextDisabled("Your visibility returns to Private until you choose it again.");
        if (!duty.AllowsServerRequests)
            ImGui.BeginDisabled();
        var requested = DrawPrimaryButton("Connect Last.fm again");
        if (!duty.AllowsServerRequests)
            ImGui.EndDisabled();
        if (requested)
            this.accountMessage = this.relinkAccount();
    }

    private void DrawLinkButton(DutyParticipationPolicy duty)
    {
        if (!duty.AllowsServerRequests)
            ImGui.BeginDisabled();

        if (DrawPrimaryButton("Connect Last.fm in browser", new Vector2(240f * ImGuiHelpers.GlobalScale, 0f)))
        {
            var error = this.startAccountLink();
            this.accountMessage = error;
        }

        if (!duty.AllowsServerRequests)
            ImGui.EndDisabled();

        if (!duty.AllowsServerRequests)
            ImGui.TextDisabled("Unavailable while duty-bound.");
    }

    private void DrawAuthorizationActions(AccountLinkRuntimeState state)
    {
        var authorizationUri = state.AuthorizationUri;
        if (authorizationUri is null)
        {
            ImGui.TextDisabled("The connection link is unavailable. Cancel and start over to create a new one.");
            ImGui.Spacing();
            return;
        }

        const string openLabel = "Open Last.fm authorization";
        const string copyLabel = "Copy connection link";
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var actionsFitInline = ImGui.GetContentRegionAvail().X >=
            GetButtonWidth(openLabel) + GetButtonWidth(copyLabel) + spacing;

        if (DrawPrimaryButton(openLabel))
        {
            this.accountMessage = this.openAuthorizationLink(authorizationUri) ??
                "Last.fm authorization was opened in your default browser.";
        }

        if (actionsFitInline)
            ImGui.SameLine();
        else
            ImGui.Spacing();

        if (DrawSecondaryButton(copyLabel))
        {
            ImGui.SetClipboardText(authorizationUri.AbsoluteUri);
            this.accountMessage = "Connection link copied to the clipboard.";
        }

        ImGui.Spacing();
    }

    private void DrawOverlayTab()
    {
        DrawSectionHeader(
            "Listening cards",
            "Each kind of card has its own settings; they appear only while that kind is shown.");

        var changed = false;
        var cards = this.configuration.ShowPlaceholderCards;
        if (ImGui.Checkbox("Show listening cards", ref cards))
        {
            this.configuration.ShowPlaceholderCards = cards;
            changed = true;
        }

        ImGui.TextDisabled("Hiding cards doesn’t change your privacy setting.");
        if (!cards)
        {
            if (changed)
                this.saveConfiguration();
            return;
        }

        ImGui.Spacing();
        this.DrawCardPreview();

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        // Only the card chosen in the preview shows its settings, so one set is visible at a time.
        if (!this.previewOtherPlayer)
        {
            var ownCard = this.configuration.ShowOwnListeningCard;
            if (ImGui.Checkbox("Show my card##XIV.fm.ShowOwnCard", ref ownCard))
            {
                this.configuration.ShowOwnListeningCard = ownCard;
                changed = true;
            }

            if (ownCard)
            {
                var ownOpacity = this.configuration.NormalizedOwnCardOpacityPercent;
                changed |= DrawPercentSlider(
                    "Background opacity",
                    "##XIV.fm.OwnCardOpacity",
                    ref ownOpacity,
                    CardAppearance.MinimumOpacityPercent,
                    CardAppearance.MaximumOpacityPercent,
                    CardAppearance.DefaultOpacityPercent,
                    out var ownOpacityEdited);
                if (ownOpacityEdited)
                {
                    this.configuration.CardOpacityPercent = CardAppearance.NormalizeOpacityPercent(ownOpacity);
                    this.previewOtherPlayer = false;
                }

                var ownSize = this.configuration.NormalizedOwnCardSizePercent;
                changed |= DrawPercentSlider(
                    "Size",
                    "##XIV.fm.OwnCardSize",
                    ref ownSize,
                    CardAppearance.MinimumSizePercent,
                    CardAppearance.MaximumSizePercent,
                    CardAppearance.DefaultSizePercent,
                    out var ownSizeEdited);
                if (ownSizeEdited)
                {
                    this.configuration.OwnCardSizePercent = CardAppearance.NormalizeSizePercent(ownSize);
                    this.previewOtherPlayer = false;
                }

            }
            else
            {
                ImGui.TextDisabled("Your card is hidden; other players’ cards still show.");
            }
        }
        else
        {
            var otherCards = this.configuration.ShowOtherListeningCards;
            if (ImGui.Checkbox("Show other players’ cards##XIV.fm.ShowOtherCards", ref otherCards))
            {
                this.configuration.ShowOtherListeningCards = otherCards;
                changed = true;
            }

            if (otherCards)
            {
                var otherOpacity = this.configuration.NormalizedOtherCardOpacityPercent;
                changed |= DrawPercentSlider(
                    "Background opacity",
                    "##XIV.fm.OtherCardOpacity",
                    ref otherOpacity,
                    CardAppearance.MinimumOpacityPercent,
                    CardAppearance.MaximumOpacityPercent,
                    CardAppearance.DefaultOpacityPercent,
                    out var otherOpacityEdited);
                if (otherOpacityEdited)
                {
                    this.configuration.OtherCardOpacityPercent = CardAppearance.NormalizeOpacityPercent(otherOpacity);
                    this.previewOtherPlayer = true;
                }

                var otherSize = this.configuration.NormalizedOtherCardSizePercent;
                changed |= DrawPercentSlider(
                    "Size",
                    "##XIV.fm.OtherCardSize",
                    ref otherSize,
                    CardAppearance.MinimumSizePercent,
                    CardAppearance.MaximumSizePercent,
                    CardAppearance.DefaultSizePercent,
                    out var otherSizeEdited);
                if (otherSizeEdited)
                {
                    this.configuration.OtherCardSizePercent = CardAppearance.NormalizeSizePercent(otherSize);
                    this.previewOtherPlayer = true;
                }

                ImGui.TextUnformatted("Show cards within");
                var range = this.configuration.NormalizedRemoteCardDistanceYalms;
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.SliderInt(
                        "##XIV.fm.RemoteCardDistance",
                        ref range,
                        OverlayVisibility.MinimumRemoteDistanceYalms,
                        OverlayVisibility.MaximumRemoteDistanceYalms,
                        "%d yalms"))
                {
                    this.configuration.RemoteCardDistanceYalms = OverlayVisibility.NormalizeRemoteDistance(range);
                }

                changed |= ImGui.IsItemDeactivatedAfterEdit();
                if (range != OverlayVisibility.DefaultRemoteDistanceYalms &&
                    ImGui.SmallButton("Reset to 8 yalms"))
                {
                    this.configuration.RemoteCardDistanceYalms = OverlayVisibility.DefaultRemoteDistanceYalms;
                    changed = true;
                }

                ImGui.TextDisabled("Hold Alt and click a card to open its track; Alt and right-click hides that player.");
            }
            else
            {
                ImGui.TextDisabled("Other players’ cards are hidden; your card still shows.");
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        var outline = this.configuration.OutlineCardText;
        if (ImGui.Checkbox("Outline card text", ref outline))
        {
            this.configuration.OutlineCardText = outline;
            changed = true;
        }

        ImGui.SameLine();
        ImGui.TextDisabled("Keeps text readable over bright scenes.");

        if (changed)
            this.saveConfiguration();
    }

    /// <summary>
    /// A labelled percentage slider with a small reset button when it differs from the default.
    /// </summary>
    /// <returns>Whether the change should be saved now (edit finished or reset).</returns>
    private static bool DrawPercentSlider(
        string label,
        string id,
        ref int value,
        int minimum,
        int maximum,
        int defaultValue,
        out bool edited)
    {
        ImGui.TextUnformatted(label);
        if (value != defaultValue)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton($"Reset to {defaultValue}%{id}"))
            {
                value = defaultValue;
                edited = true;
                return true;
            }
        }

        ImGui.SetNextItemWidth(-1f);
        edited = ImGui.SliderInt(id, ref value, minimum, maximum, "%d%%");
        return ImGui.IsItemDeactivatedAfterEdit();
    }

    private void DrawCardPreview()
    {
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.TextUnformatted("Preview");
        ImGui.SameLine();
        // Unique IDs: the settings below reuse these labels.
        if (ImGui.RadioButton("My card##XIV.fm.PreviewMine", !this.previewOtherPlayer))
            this.previewOtherPlayer = false;
        ImGui.SameLine();
        if (ImGui.RadioButton("Other players##XIV.fm.PreviewOthers", this.previewOtherPlayer))
            this.previewOtherPlayer = true;

        var card = this.overlaySnapshot().Cards.FirstOrDefault(candidate => candidate.IsLocal) ?? SampleCard;
        // Other players see their own frames, not the developer's gold one.
        if (this.previewOtherPlayer)
            card = card with { SupportUrl = null };
        this.artworkCache.TryGet(card.ArtworkUrl, out var artwork);
        var cardScale = scale * CardAppearance.ToScale(this.previewOtherPlayer
            ? this.configuration.NormalizedOtherCardSizePercent
            : this.configuration.NormalizedOwnCardSizePercent);
        var cardSize = ListeningCardPainter.Measure(card, artwork is not null, cardScale);

        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var height = 136f * scale;
        var origin = ImGui.GetCursorScreenPos();
        var maximum = origin + new Vector2(width, height);
        ImGui.Dummy(new Vector2(width, height));

        // Dark to bright, like the scenes a card appears over.
        var drawList = ImGui.GetWindowDrawList();
        drawList.PushClipRect(origin, maximum, true);
        var dark = ImGui.GetColorU32(new Vector4(0.1f, 0.12f, 0.14f, 1f));
        var bright = ImGui.GetColorU32(new Vector4(0.93f, 0.94f, 0.92f, 1f));
        drawList.AddRectFilledMultiColor(origin, maximum, dark, bright, bright, dark);
        var cardMinimum = origin + ((new Vector2(width, height) - cardSize) / 2f);
        this.previewPainter.Draw(
            drawList,
            card,
            artwork,
            cardMinimum,
            cardSize,
            cardScale,
            CardAppearance.ToOpacity(this.previewOtherPlayer
                ? this.configuration.NormalizedOtherCardOpacityPercent
                : this.configuration.NormalizedOwnCardOpacityPercent),
            this.configuration.OutlineCardText,
            isHovered: false,
            clipToWindow: true);
        drawList.PopClipRect();
        ImGui.Spacing();
    }

    private void DrawPrivacyTab()
    {
        DrawSectionHeader(
            "Who can see your listening card?",
            "You see other players’ cards only through the audience you share with.");

        var visibility = this.configuration.Visibility;
        if (DrawChoiceCard(
                "XIV.fm.Visibility.Private",
                "Private",
                "Only you see your card. You don’t see other players’ cards.",
                visibility == VisibilityMode.Private,
                true))
        {
            this.SetVisibility(VisibilityMode.Private);
        }

        if (DrawChoiceCard(
                "XIV.fm.Visibility.Public",
                "Public",
                "Anyone using XIV.fm as Public in your location can see your card, and you can see theirs.",
                visibility == VisibilityMode.Public,
                true))
        {
            this.SetVisibility(VisibilityMode.Public);
        }

        var relayState = this.relayCoordinator.State;
        var selectedRelayCount = this.configuration.SelectedRelayIds.Count;
        var hasLinkedAccount = this.hasInstallationCredential();
        var customEnabled = hasLinkedAccount && selectedRelayCount > 0;
        if (DrawChoiceCard(
                "XIV.fm.Visibility.Custom",
                "Custom Relays",
                customEnabled
                    ? $"Only members of your {selectedRelayCount} selected Relay{(selectedRelayCount == 1 ? string.Empty : "s")} in your location can see your card, and you can see theirs."
                    : hasLinkedAccount
                        ? "Select at least one joined Relay below."
                        : "Connect Last.fm to share with Relays.",
                visibility == VisibilityMode.Custom,
                customEnabled))
        {
            this.SetVisibility(VisibilityMode.Custom);
        }

        if (hasLinkedAccount)
        {
            ImGui.TextUnformatted("Relay audience");
            ImGui.TextDisabled(visibility == VisibilityMode.Custom
                ? "Choose up to five Relays. At least one must stay selected."
                : "Choose up to five Relays. They apply when you select Custom Relays.");
            if (relayState.Relays.IsEmpty)
            {
                ImGui.TextDisabled(relayState.Status is RelayRuntimeStatus.Idle or RelayRuntimeStatus.Loading
                    ? "Loading your joined Relays…"
                    : "Create or join a Relay on the Relays tab first.");
            }
            else
            {
                foreach (var relay in relayState.Relays)
                {
                    ImGui.PushID($"PrivacyRelay.{relay.RelayId:D}");
                    var selected = this.configuration.SelectedRelayIds.Contains(relay.RelayId);
                    var canSelect = selected
                        ? RelaySelection.CanDeselect(this.configuration.SelectedRelayIds, relay.RelayId, visibility)
                        : RelaySelection.CanSelect(this.configuration.SelectedRelayIds, relay.RelayId);
                    if (!canSelect)
                        ImGui.BeginDisabled();
                    if (ImGui.Checkbox(relay.Name, ref selected))
                        this.SetRelaySelected(relay.RelayId, selected);
                    if (!canSelect)
                        ImGui.EndDisabled();
                    ImGui.SameLine();
                    ImGui.TextDisabled(relay.IsOwner ? "Owner" : "Member");
                    ImGui.PopID();
                }

                if (selectedRelayCount >= RelaySelection.MaximumSelectedRelays)
                    ImGui.TextDisabled("Five Relays selected · deselect one to choose another.");
            }
        }

        this.DrawHiddenPlayers();
    }

    private void DrawHiddenPlayers()
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextUnformatted("Hidden players");
        if (this.configuration.HiddenPlayers.Count == 0)
        {
            ImGui.TextDisabled("Hold Alt and right-click a card to hide that player’s cards.");
            return;
        }

        ImGui.TextDisabled("You don’t see these players’ cards. They can still see yours.");
        foreach (var player in this.configuration.HiddenPlayers.ToArray())
        {
            ImGui.PushID($"Hidden.{player.Name}.{player.HomeWorldId}");
            if (DrawSecondaryButton("Show"))
                this.unhidePlayer(player);
            ImGui.SameLine();
            ImGui.TextUnformatted(player.ToString());
            ImGui.PopID();
        }
    }

    private void DrawRelaysTab()
    {
        DrawSectionHeader(
            "Custom Relays",
            "Share your card only with groups you choose.");

        if (!this.hasInstallationCredential())
        {
            DrawStatusPanel(
                "Connect Last.fm first",
                "Relays are tied securely to your linked XIV.fm account.",
                Neutral);
            return;
        }

        var duty = this.dutyPolicy();
        var state = this.relayCoordinator.State;
        var requestBusy = state.Status is RelayRuntimeStatus.Loading or RelayRuntimeStatus.Working;
        var busy = requestBusy || !string.IsNullOrWhiteSpace(state.CreatedInvitationToken);
        var disabled = !duty.AllowsServerRequests || busy;

        // Only states that need attention get a panel; confirmations stay a single quiet line.
        if (state.Status == RelayRuntimeStatus.SuspendedDuty || !duty.AllowsServerRequests)
        {
            DrawStatusPanel(
                "Paused while in duty",
                "Relay information remains visible, but XIV.fm makes no Relay requests while you are duty-bound.",
                Warning);
        }
        else if (!string.IsNullOrWhiteSpace(state.Error))
        {
            DrawStatusPanel("Relay action failed", state.Error, Danger);
        }

        if (!string.IsNullOrWhiteSpace(this.relayMessage))
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(Neutral, this.relayMessage);
            ImGui.PopTextWrapPos();
            ImGui.Spacing();
        }

        ImGui.TextUnformatted("Join a Relay");
        ImGui.TextDisabled("Paste an invitation someone shared with you.");
        const string joinRelayLabel = "Join";
        ImGui.SetNextItemWidth(GetInlineInputWidth(joinRelayLabel));
        ImGui.InputTextWithHint(
            "##XIV.fm.RelayInvitationToken",
            "Invitation",
            ref this.invitationToken,
            512,
            ImGuiInputTextFlags.Password);
        ImGui.SameLine();
        if (disabled)
            ImGui.BeginDisabled();
        if (DrawPrimaryButton(joinRelayLabel))
        {
            if (this.relayCoordinator.TryAcceptInvitation(this.invitationToken, out var error))
            {
                this.invitationToken = string.Empty;
                this.relayMessage = null;
            }
            else
            {
                this.relayMessage = error;
            }
        }

        if (disabled)
            ImGui.EndDisabled();

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextUnformatted("Your Relays");
        ImGui.SameLine();
        if (disabled)
            ImGui.BeginDisabled();
        if (ImGui.SmallButton("Refresh"))
            this.RunRelayAction(this.relayCoordinator.TryRefresh);
        if (disabled)
            ImGui.EndDisabled();

        if (requestBusy)
            ImGui.TextDisabled(state.Message ?? "Updating…");
        else if (!string.IsNullOrWhiteSpace(state.Message))
            ImGui.TextColored(Success, state.Message);

        if (state.Relays.IsEmpty)
        {
            ImGui.TextDisabled(state.Status == RelayRuntimeStatus.Idle
                ? "Refresh to load your Relays."
                : "You aren’t in any Relays yet.");
        }
        else
        {
            this.DrawRelayTable(state, duty, busy);
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextUnformatted("Create a Relay");
        ImGui.TextDisabled("3–48 characters. You can own up to three.");
        const string createRelayLabel = "Create";
        ImGui.SetNextItemWidth(GetInlineInputWidth(createRelayLabel));
        ImGui.InputTextWithHint("##XIV.fm.NewRelayName", "Relay name", ref this.newRelayName, 96);
        ImGui.SameLine();
        if (disabled)
            ImGui.BeginDisabled();
        if (DrawPrimaryButton(createRelayLabel))
        {
            if (this.relayCoordinator.TryCreate(this.newRelayName, out var error))
            {
                this.newRelayName = string.Empty;
                this.relayMessage = null;
            }
            else
            {
                this.relayMessage = error;
            }
        }

        if (disabled)
            ImGui.EndDisabled();
    }

    private void DrawRelayTable(
        RelayRuntimeState state,
        DutyParticipationPolicy duty,
        bool busy)
    {
        var tableFlags = ImGuiTableFlags.BordersOuter |
            ImGuiTableFlags.BordersInnerH |
            ImGuiTableFlags.RowBg |
            ImGuiTableFlags.SizingStretchProp;
        if (ImGui.BeginTable("XIV.fm.Relays", 3, tableFlags))
        {
            ImGui.TableSetupColumn("Group", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Access", ImGuiTableColumnFlags.WidthFixed, 72f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn("Members", ImGuiTableColumnFlags.WidthFixed, 72f * ImGuiHelpers.GlobalScale);
            ImGui.TableHeadersRow();

            foreach (var relay in state.Relays)
            {
                ImGui.PushID(relay.RelayId.ToString("D"));
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                var expanded = this.expandedRelayId == relay.RelayId;
                // The open row's arrow is gold so it's clear which Relay the details below belong to.
                if (expanded)
                {
                    ImGui.PushStyleColor(ImGuiCol.Button, Accent);
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Accent);
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, Accent);
                    ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.12f, 0.12f, 0.12f, 1f));
                }

                var toggled = ImGui.ArrowButton("##Details", expanded ? ImGuiDir.Down : ImGuiDir.Right);
                if (expanded)
                    ImGui.PopStyleColor(4);
                if (toggled)
                {
                    if (expanded)
                    {
                        this.expandedRelayId = null;
                        this.pendingManagementRelayId = null;
                    }
                    else
                    {
                        this.expandedRelayId = relay.RelayId;
                        this.confirmingLeaveRelayId = null;
                        this.confirmingDeleteRelayId = null;
                        this.confirmingKickMembershipId = null;
                        if (state.ManagedRelayId != relay.RelayId)
                            this.pendingManagementRelayId = relay.RelayId;
                        if (relay.IsOwner)
                        {
                            this.renameRelayId = relay.RelayId;
                            this.renameRelayName = relay.Name;
                        }
                    }
                }

                ImGui.SameLine();
                ImGui.TextUnformatted(relay.Name);
                ImGui.TableSetColumnIndex(1);
                if (relay.IsOwner)
                    ImGui.TextColored(Accent, "Owner");
                else
                    ImGui.TextUnformatted("Member");
                ImGui.TableSetColumnIndex(2);
                ImGui.TextUnformatted(relay.MemberCount.ToString(CultureInfo.InvariantCulture));
                ImGui.PopID();
            }

            ImGui.EndTable();
        }

        if (this.expandedRelayId is not Guid expandedRelayId)
            return;

        var expandedRelay = state.Relays.FirstOrDefault(relay => relay.RelayId == expandedRelayId);
        if (expandedRelay is null)
        {
            this.expandedRelayId = null;
            this.pendingManagementRelayId = null;
            return;
        }

        if (state.ManagedRelayId != expandedRelay.RelayId &&
            this.pendingManagementRelayId == expandedRelay.RelayId &&
            duty.AllowsServerRequests &&
            !busy)
        {
            this.pendingManagementRelayId = null;
            this.RunRelayAction((out string? error) =>
                this.relayCoordinator.TryLoadManagement(expandedRelay.RelayId, expandedRelay.IsOwner, out error));
        }
        else if (state.ManagedRelayId == expandedRelay.RelayId)
        {
            this.pendingManagementRelayId = null;
        }

        this.DrawRelayDetails(expandedRelay, state, duty, busy);
    }

    private void DrawRelayDetails(
        RelayResponse relay,
        RelayRuntimeState state,
        DutyParticipationPolicy duty,
        bool busy)
    {
        ImGui.PushID($"Details.{relay.RelayId:D}");
        try
        {
            ImGui.Spacing();
            ImGui.TextUnformatted(relay.Name);
            ImGui.SameLine();
            DrawLabelBadge(relay.IsOwner ? "Owner" : "Member", relay.IsOwner ? Accent : Neutral);
            DrawKeyValue("Members", relay.MemberCount.ToString(CultureInfo.InvariantCulture));
            if (relay.IsOwner)
            {
                DrawKeyValue("Created", FormatTimestamp(relay.CreatedAt));
                DrawKeyValue("Last updated", FormatTimestamp(relay.UpdatedAt));
            }

            if (relay.IsOwner)
            {
                if (state.ManagedRelayId == relay.RelayId)
                {
                    this.DrawRelayManagement(relay, state, duty, busy);
                }
                else if (busy)
                {
                    ImGui.TextDisabled("Loading owner controls…");
                }
                else if (!duty.AllowsServerRequests)
                {
                    ImGui.TextDisabled("Owner controls will load automatically after you leave the duty.");
                }
                else if (!string.IsNullOrWhiteSpace(state.Error))
                {
                    ImGui.TextDisabled("Owner controls could not be loaded. Close and reopen this group to retry.");
                }
            }
            else
            {
                DrawRelayMemberList(relay, state);
                this.DrawRelayMemberActions(relay, duty, busy);
            }
        }
        finally
        {
            ImGui.PopID();
        }
    }

    // Members see who is in the Relay and who owns it; only owners get the management table.
    private static void DrawRelayMemberList(RelayResponse relay, RelayRuntimeState state)
    {
        ImGui.Spacing();
        ImGui.TextUnformatted("Members");
        if (state.ManagedRelayId != relay.RelayId)
        {
            ImGui.TextDisabled("Loading members…");
            return;
        }

        if (!ImGui.BeginTable(
                "RelayMemberList",
                1,
                ImGuiTableFlags.BordersOuter | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.RowBg))
        {
            return;
        }

        // Owner first, then members in the order they joined.
        foreach (var member in state.Members.OrderByDescending(member => member.IsOwner))
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextUnformatted(member.LastFmAccountName);
            if (member.IsOwner)
            {
                ImGui.SameLine();
                DrawLabelBadge("Owner", Accent);
            }
        }

        ImGui.EndTable();
    }

    private void DrawRelayMemberActions(
        RelayResponse relay,
        DutyParticipationPolicy duty,
        bool busy)
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.TextUnformatted("Membership options");
        if (this.confirmingLeaveRelayId != relay.RelayId)
        {
            if (!duty.AllowsServerRequests || busy)
                ImGui.BeginDisabled();
            if (DrawOutlinedDangerButton("Leave Relay"))
                this.confirmingLeaveRelayId = relay.RelayId;
            if (!duty.AllowsServerRequests || busy)
                ImGui.EndDisabled();
            return;
        }

        DrawStatusPanel(
            "Leave this Relay?",
            "You’ll stop receiving its presence immediately and will need a new invitation to return.",
            Warning);
        if (!duty.AllowsServerRequests || busy)
            ImGui.BeginDisabled();
        if (DrawDangerButton("Leave"))
        {
            if (this.relayCoordinator.TryLeave(relay.RelayId, out var error))
            {
                this.confirmingLeaveRelayId = null;
                this.expandedRelayId = null;
            }
            else
            {
                this.relayMessage = error;
            }
        }

        if (!duty.AllowsServerRequests || busy)
            ImGui.EndDisabled();
        ImGui.SameLine();
        if (DrawSecondaryButton("Cancel"))
            this.confirmingLeaveRelayId = null;
    }

    private void DrawRelayManagement(
        RelayResponse relay,
        RelayRuntimeState state,
        DutyParticipationPolicy duty,
        bool busy)
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.TextUnformatted("Owner controls");

        if (this.renameRelayId != relay.RelayId)
        {
            this.renameRelayId = relay.RelayId;
            this.renameRelayName = relay.Name;
        }

        const string renameRelayLabel = "Rename";
        ImGui.SetNextItemWidth(GetInlineInputWidth(renameRelayLabel));
        ImGui.InputText("##RenameRelay", ref this.renameRelayName, 96);
        ImGui.SameLine();
        if (!duty.AllowsServerRequests || busy)
            ImGui.BeginDisabled();
        if (DrawSecondaryButton(renameRelayLabel))
            this.RunRelayAction((out string? error) => this.relayCoordinator.TryRename(relay.RelayId, this.renameRelayName, out error));
        if (!duty.AllowsServerRequests || busy)
            ImGui.EndDisabled();

        ImGui.Spacing();
        ImGui.TextUnformatted("Invitations");
        ImGui.TextDisabled("Each invitation expires within seven days and can be used once.");
        if (!duty.AllowsServerRequests || busy)
            ImGui.BeginDisabled();
        if (DrawPrimaryButton("Create invitation"))
            this.RunRelayAction((out string? error) => this.relayCoordinator.TryCreateInvitation(relay.RelayId, out error));
        if (!duty.AllowsServerRequests || busy)
            ImGui.EndDisabled();

        if (!string.IsNullOrWhiteSpace(state.CreatedInvitationToken))
        {
            DrawStatusPanel(
                "Copy this invitation now",
                "The secret is shown only once. Send it privately to one person.",
                Warning);
            var secret = state.CreatedInvitationToken;
            ImGui.SetNextItemWidth(-1f);
            ImGui.InputText("##CreatedInvitationToken", ref secret, 512, ImGuiInputTextFlags.ReadOnly);
            if (DrawPrimaryButton("Copy invitation"))
            {
                ImGui.SetClipboardText(secret);
                this.relayMessage = "Invitation copied to the clipboard.";
            }

            ImGui.SameLine();
            if (DrawSecondaryButton("I’ve saved it"))
                this.relayCoordinator.ClearInvitationSecret();
            return;
        }

        if (state.Invitations.IsEmpty)
        {
            ImGui.TextDisabled("No invitations have been created yet.");
        }
        else if (ImGui.BeginTable(
                     "RelayInvitations",
                     3,
                     ImGuiTableFlags.BordersOuter | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.RowBg))
        {
            ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed, 64f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn("Expires", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Option", ImGuiTableColumnFlags.WidthFixed, 78f * ImGuiHelpers.GlobalScale);
            ImGui.TableHeadersRow();
            foreach (var invitation in state.Invitations)
            {
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.TextUnformatted(invitation.AcceptedAt is not null ? "Used" : "Active");
                ImGui.TableSetColumnIndex(1);
                ImGui.TextUnformatted(FormatTimestamp(invitation.ExpiresAt));
                ImGui.TableSetColumnIndex(2);
                if (invitation.AcceptedAt is null)
                {
                    if (!duty.AllowsServerRequests || busy)
                        ImGui.BeginDisabled();
                    if (DrawOutlinedDangerButton($"Revoke##{invitation.InvitationId:D}"))
                    {
                        this.RunRelayAction((out string? error) => this.relayCoordinator.TryRevokeInvitation(
                            relay.RelayId,
                            invitation.InvitationId,
                            out error));
                    }

                    if (!duty.AllowsServerRequests || busy)
                        ImGui.EndDisabled();
                }
                else
                {
                    ImGui.TextDisabled("—");
                }
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextUnformatted("Members");
        if (ImGui.BeginTable(
                "RelayMembers",
                3,
                ImGuiTableFlags.BordersOuter | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.RowBg))
        {
            ImGui.TableSetupColumn("Account", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Joined", ImGuiTableColumnFlags.WidthFixed, 112f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn("Option", ImGuiTableColumnFlags.WidthFixed, 152f * ImGuiHelpers.GlobalScale);
            ImGui.TableHeadersRow();
            foreach (var member in state.Members)
            {
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.TextUnformatted(member.LastFmAccountName);
                if (member.IsOwner)
                {
                    ImGui.SameLine();
                    DrawLabelBadge("Owner", Accent);
                }

                ImGui.TableSetColumnIndex(1);
                ImGui.TextUnformatted(FormatTimestamp(member.JoinedAt));
                ImGui.TableSetColumnIndex(2);
                if (member.IsOwner)
                {
                    ImGui.TextDisabled("—");
                    continue;
                }

                if (this.confirmingKickMembershipId == member.MembershipId)
                {
                    if (!duty.AllowsServerRequests || busy)
                        ImGui.BeginDisabled();
                    if (DrawDangerButton($"Confirm##{member.MembershipId:D}"))
                    {
                        if (this.relayCoordinator.TryKickMember(relay.RelayId, member.MembershipId, out var error))
                            this.confirmingKickMembershipId = null;
                        else
                            this.relayMessage = error;
                    }

                    if (!duty.AllowsServerRequests || busy)
                        ImGui.EndDisabled();
                    ImGui.SameLine();
                    if (DrawSecondaryButton($"Cancel##{member.MembershipId:D}"))
                        this.confirmingKickMembershipId = null;
                }
                else
                {
                    if (!duty.AllowsServerRequests || busy)
                        ImGui.BeginDisabled();
                    if (DrawOutlinedDangerButton($"Remove##{member.MembershipId:D}"))
                        this.confirmingKickMembershipId = member.MembershipId;
                    if (!duty.AllowsServerRequests || busy)
                        ImGui.EndDisabled();
                }
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.Separator();
        if (this.confirmingDeleteRelayId != relay.RelayId)
        {
            if (DrawOutlinedDangerButton("Delete Relay"))
                this.confirmingDeleteRelayId = relay.RelayId;
        }
        else
        {
            DrawStatusPanel(
                "Delete this Relay?",
                "This immediately removes every membership, invitation, and active Relay publication. It cannot be undone.",
                Danger);
            if (!duty.AllowsServerRequests || busy)
                ImGui.BeginDisabled();
            if (DrawDangerButton("Delete permanently"))
            {
                if (this.relayCoordinator.TryDelete(relay.RelayId, out var error))
                    this.confirmingDeleteRelayId = null;
                else
                    this.relayMessage = error;
            }

            if (!duty.AllowsServerRequests || busy)
                ImGui.EndDisabled();
            ImGui.SameLine();
            if (DrawSecondaryButton("Cancel"))
                this.confirmingDeleteRelayId = null;
        }
    }

    private void SetRelaySelected(Guid relayId, bool selected)
    {
        var relayIds = RelaySelection.Normalize(this.configuration.SelectedRelayIds).ToList();
        if (selected)
        {
            if (!RelaySelection.CanSelect(relayIds, relayId) || relayIds.Contains(relayId))
                return;
            relayIds.Add(relayId);
        }
        else
        {
            if (!RelaySelection.CanDeselect(relayIds, relayId, this.configuration.Visibility))
                return;
            relayIds.Remove(relayId);
        }

        this.configuration.SelectedRelayIds = RelaySelection.Normalize(relayIds).ToList();
        this.saveConfiguration();
        if (this.configuration.Visibility == VisibilityMode.Custom)
            this.requestSync();
    }

    private void RunRelayAction(RelayAction action)
    {
        if (!action(out var error))
            this.relayMessage = error;
        else
            this.relayMessage = null;
    }

    private static string FormatTimestamp(DateTimeOffset timestamp) =>
        timestamp.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private delegate bool RelayAction(out string? error);

    private void DrawDiagnosticsTab()
    {
        var duty = this.dutyPolicy();
        var link = this.linkState();
        var sync = this.syncState();
        var snapshot = this.overlaySnapshot();
        var render = this.renderDiagnostics();

        DrawSectionHeader(
            "Runtime diagnostics",
            "Live state for troubleshooting account, sync, matching, and card rendering issues.");

        DrawKeyValue("Duty", duty.IsInDuty ? "Bound · participation paused" : "Not bound");
        DrawKeyValue("Account link", link.Status.ToString());
        DrawKeyValue("Sync", sync.Status.ToString());
        DrawKeyValue("Visibility", this.configuration.Visibility.ToString());
        DrawKeyValue("My card opacity", $"{this.configuration.NormalizedOwnCardOpacityPercent}%");
        DrawKeyValue("Other card opacity", $"{this.configuration.NormalizedOtherCardOpacityPercent}%");
        DrawKeyValue("My card size", $"{this.configuration.NormalizedOwnCardSizePercent}%");
        DrawKeyValue("Other card size", $"{this.configuration.NormalizedOtherCardSizePercent}%");
        DrawKeyValue("Own card", this.configuration.ShowOwnListeningCard ? "Visible" : "Hidden");
        DrawKeyValue("Location", snapshot.Location?.ToString() ?? "Unavailable");
        DrawKeyValue("Snapshot cards", snapshot.Cards.Length.ToString(CultureInfo.InvariantCulture));

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextUnformatted("Render pipeline");
        ImGui.TextDisabled("Requested → matched → in range → projected → drawn");
        DrawKeyValue(
            "Cards",
            $"{render.RequestedCards} → {render.MatchedPlayers} → {render.InRangePlayers} → {render.ProjectedAnchors} → {render.RenderedCards}");
        DrawKeyValue(
            "Local anchor height",
            render.LocalNameplateHeightYalms is float height ? $"{height:F2} yalms" : "Unavailable");

        if (!string.IsNullOrWhiteSpace(sync.Error))
        {
            ImGui.Spacing();
            DrawStatusPanel("Sync error", sync.Error, Danger);
        }

        if (!string.IsNullOrWhiteSpace(link.Error))
        {
            ImGui.Spacing();
            DrawStatusPanel("Link error", link.Error, Danger);
        }

        ImGui.Spacing();
        ImGui.Separator();
        if (ImGui.CollapsingHeader("Development server"))
            this.DrawDevelopmentServerSettings();
    }

    private void DrawDevelopmentServerSettings()
    {
        ImGui.TextWrapped("Private testing only. Production servers require HTTPS; HTTP is accepted only for loopback addresses.");
        ImGui.Spacing();

        var enabled = this.configuration.DeveloperServerEnabled;
        if (ImGui.Checkbox("Use development server", ref enabled))
        {
            this.cancelAccountLink();
            this.relayCoordinator.Reset();
            this.configuration.DeveloperServerEnabled = enabled;
            this.configuration.Visibility = VisibilityMode.Private;
            this.configuration.SelectedRelayIds.Clear();
            this.saveConfiguration();
            this.requestSync();
        }

        if (enabled)
        {
            ImGui.Spacing();
            DrawStatusPanel(
                "Development mode is active",
                "Account linking and sync use the development server below.",
                Warning);
        }

        if (!enabled)
            ImGui.BeginDisabled();

        var baseUrl = this.configuration.DeveloperServerBaseUrl;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputText("##XIV.fm.DevelopmentServerUrl", ref baseUrl, 512))
        {
            this.cancelAccountLink();
            this.relayCoordinator.Reset();
            this.configuration.DeveloperServerBaseUrl = baseUrl.Trim();
            this.configuration.Visibility = VisibilityMode.Private;
            this.configuration.SelectedRelayIds.Clear();
            this.saveConfiguration();
        }

        ImGui.TextDisabled("Development server URL");

        var mocks = this.configuration.DeveloperMockRemoteCards;
        if (ImGui.Checkbox("Show remote mock cards", ref mocks))
        {
            this.configuration.DeveloperMockRemoteCards = mocks;
            this.saveConfiguration();
        }

        if (!enabled)
            ImGui.EndDisabled();
    }

    private void SetVisibility(VisibilityMode visibility)
    {
        this.configuration.Visibility = visibility;
        this.saveConfiguration();
        this.requestSync();
    }

    private static void DrawSectionHeader(string title, string description)
    {
        ImGui.Spacing();
        ImGui.TextColored(Accent, title);
        ImGui.TextWrapped(description);
        ImGui.Spacing();
    }

    private static void DrawStatusPanel(string title, string body, Vector4 tone)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var padding = 12f * scale;
        var textWidth = MathF.Max(1f, width - (padding * 2f));
        var titleHeight = ImGui.GetTextLineHeight();
        var bodySize = ImGui.CalcTextSize(body, false, textWidth);
        var gap = 5f * scale;
        var height = MathF.Max(72f * scale, (padding * 2f) + titleHeight + gap + bodySize.Y);
        var origin = ImGui.GetCursorScreenPos();
        var maximum = origin + new Vector2(width, height);
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(origin, maximum, ImGui.GetColorU32(PanelSurface), 6f * scale);
        drawList.AddRect(origin, maximum, ImGui.GetColorU32(PanelBorder), 6f * scale);
        drawList.AddRectFilled(
            origin,
            new Vector2(origin.X + (3f * scale), maximum.Y),
            ImGui.GetColorU32(tone),
            6f * scale);

        ImGui.SetCursorScreenPos(origin + new Vector2(padding, padding));
        ImGui.TextColored(tone, title);
        ImGui.SetCursorScreenPos(origin + new Vector2(padding, padding + titleHeight + gap));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + textWidth);
        ImGui.TextUnformatted(body);
        ImGui.PopTextWrapPos();
        ImGui.SetCursorScreenPos(new Vector2(origin.X, maximum.Y + (8f * scale)));
    }

    private static bool DrawChoiceCard(
        string id,
        string title,
        string description,
        bool selected,
        bool enabled)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var horizontalPadding = 13f * scale;
        var indicatorSpace = 42f * scale;
        var descriptionWidth = MathF.Max(1f, width - horizontalPadding - indicatorSpace);
        var titleHeight = ImGui.GetTextLineHeight();
        var descriptionSize = ImGui.CalcTextSize(description, false, descriptionWidth);
        var textGap = 5f * scale;
        var height = MathF.Max(
            66f * scale,
            (20f * scale) + titleHeight + textGap + descriptionSize.Y);
        var origin = ImGui.GetCursorScreenPos();

        if (!enabled)
            ImGui.BeginDisabled();
        var clicked = ImGui.InvisibleButton(id, new Vector2(width, height));
        var hovered = enabled && ImGui.IsItemHovered();
        if (!enabled)
            ImGui.EndDisabled();

        var style = ImGui.GetStyle();
        var drawList = ImGui.GetWindowDrawList();
        var background = selected
            ? Vector4.Lerp(PanelSurface, WithAlpha(Accent, PanelSurface.W), 0.16f)
            : hovered ? PanelSurfaceHovered : PanelSurface;
        var border = selected
            ? WithAlpha(Accent, 0.82f)
            : PanelBorder;
        var titleColor = enabled
            ? style.Colors[(int)ImGuiCol.Text]
            : style.Colors[(int)ImGuiCol.TextDisabled];
        var descriptionColor = style.Colors[(int)ImGuiCol.TextDisabled];
        var maximum = origin + new Vector2(width, height);

        drawList.AddRectFilled(origin, maximum, ImGui.GetColorU32(background), 6f * scale);
        drawList.AddRect(origin, maximum, ImGui.GetColorU32(border), 6f * scale);
        if (selected)
        {
            drawList.AddRectFilled(
                origin,
                new Vector2(origin.X + (3f * scale), maximum.Y),
                ImGui.GetColorU32(Accent),
                6f * scale);
        }

        var textOrigin = origin + new Vector2(horizontalPadding, 10f * scale);
        drawList.AddText(textOrigin, ImGui.GetColorU32(titleColor), title);
        drawList.AddText(
            ImGui.GetFont(),
            ImGui.GetFontSize(),
            textOrigin + new Vector2(0f, titleHeight + textGap),
            ImGui.GetColorU32(descriptionColor),
            description,
            descriptionWidth);

        var indicatorCenter = new Vector2(maximum.X - (18f * scale), origin.Y + (height / 2f));
        drawList.AddCircle(
            indicatorCenter,
            6f * scale,
            ImGui.GetColorU32(selected ? Accent : border),
            0,
            1.5f * scale);
        if (selected)
            drawList.AddCircleFilled(indicatorCenter, 3f * scale, ImGui.GetColorU32(Accent));

        ImGui.Spacing();
        return enabled && clicked;
    }

    private static void DrawKeyValue(string label, string value)
    {
        var startX = ImGui.GetCursorPosX();
        ImGui.TextDisabled(label);
        ImGui.SameLine();
        ImGui.SetCursorPosX(startX + (170f * ImGuiHelpers.GlobalScale));
        ImGui.TextWrapped(value);
    }

    private static float GetButtonWidth(string label) =>
        ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2f);

    private static float GetInlineInputWidth(string buttonLabel) =>
        MathF.Max(
            1f,
            ImGui.GetContentRegionAvail().X - GetButtonWidth(buttonLabel) - ImGui.GetStyle().ItemSpacing.X);

    private static void AlignNextButtonRight(string label)
    {
        var buttonWidth = GetButtonWidth(label);
        var availableWidth = ImGui.GetContentRegionAvail().X;
        if (availableWidth > buttonWidth)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + availableWidth - buttonWidth);
    }
}
