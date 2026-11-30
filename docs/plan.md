# XIV.fm development plan

_Status: active_

_Visual direction: placeholder until Phase 6_

## Delivery principles

- Build thin, testable vertical slices.
- Resolve risky provider/game integrations before visual polish.
- Keep the plugin usable in development at every milestone.
- Introduce infrastructure only when a feature requires it.
- Measure upstream traffic and freshness rather than estimating production capacity from request counts alone.

## Phase 0 — repository foundation

- [x] Bootstrap the independent `platis/XIV.fm` workspace.
- [x] Configure exact `XIV.fm` assembly, manifest, and root namespace names.
- [x] Pin .NET 10.0.301 and Dalamud.NET.Sdk 15.0.0.
- [x] Add deterministic builds, package lockfiles, formatting, tests, and a single check command.
- [x] Document product scope, architecture, Custom Relays, limits, and release rules.
- [x] Create a placeholder card projected above the local character.
- [x] Verify the packaged development plugin in FFXIV/Dalamud.
  - v0.1.1 loads successfully, renders the local placeholder, and responds correctly to the `/xivfm` overlay toggle.
- [x] Confirm the placeholder follows real nameplates across representative races, camera distances, and UI scales.
  - The development card renders slightly too high; final vertical placement is deferred to Phase 6 visual design.

**Exit:** CI and local checks pass, and an in-game screenshot/test confirms the anchor behavior.

## Phase 1 — plugin state and anchoring foundation

_Status: complete; validated in game through v0.1.2_

- [x] Replace direct renderer state with atomic immutable overlay snapshots.
- [x] Define typed character identity with strict name and home-world matching.
- [x] Define location-scope models from typed current-world, territory, map, and instance APIs.
- [x] Support local and remote card instances through one renderer pipeline.
- [x] Add client-side 8-yalm filtering with a configurable 1–20 range for remote players.
- [x] Handle login/logout, typed location changes, object disappearance, projection failure, and plugin disposal.
- [x] Hide all cards while bound by duty and define the same gate for every future server request.
  - v0.1.2 was validated entering and leaving a duty: cards and participation suspend immediately, `/xivfm status` reports the duty state, and cards resume after exit.
- [x] Add developer-only remote mock state.
- [x] Add projected-anchor pipeline diagnostics.

**Exit:** deterministic mock cards follow loaded player characters safely; there is still no production network dependency.

## Phase 2 — contracts and server foundation

_Status: complete; validated through typed client/API integration tests and the disposable durable container stack_

- [x] Add versioned `XIV.fm.Contracts` and an OpenAPI document, including duty-suspended client behavior.
- [x] Scaffold ASP.NET Core API, Application, Domain, and Infrastructure projects.
- [x] Implement structured errors, request IDs, validation, health, readiness, and metrics.
- [x] Add PostgreSQL migrations and Redis adapters through testable ports.
- [x] Add internal installation provisioning, durable rotation/revocation, and route limits.
  - Initial provisioning is reserved for account-link completion; there is no unauthenticated provisioning endpoint.
- [x] Add pinned container infrastructure without exposing public ports.
  - In-process tests cover the typed plugin client, health, authentication, sync, credential lifecycle, validation, snapshot reuse, and structured errors.
  - The disposable stack publishes only a loopback API port and verifies PostgreSQL credential hashes and Redis heartbeat TTLs.

**Exit:** an authenticated test plugin can sync against the local server; no Last.fm or social presence yet.

## Phase 3 — Last.fm linking and local listening

_Status: complete; live provider linking, polling, sync, and in-game local-card rendering validated through v0.1.4_

- [x] Implement short-lived browser/device link sessions with replay protection.
- [x] Complete Last.fm authorization server-side and record the canonical account.
- [x] Discard the Last.fm session key after identity proof while the product is read-only.
- [x] Implement normalized track mapping, one polling stream per active account, cache, single-flight, playing-first adaptive 15/60-second scheduling, jitter, backoff, circuit breaking, and a global request budget.
- [x] Return own cached track with freshness/stale metadata through sync.
- [x] Drive the local placeholder card from real linked state.
- [x] Load-test the scheduler and review Last.fm terms/limits before public use.
  - Simulated tests cover 100 worst-case active accounts across 1,000 installation notifications and 200 mixed-use cached accounts.
  - The provider publishes no guaranteed numeric quota. [`lastfm-compliance.md`](lastfm-compliance.md) records the non-commercial, attribution/link, and caching constraints, and the owner's 2026-11-28 decisions on artwork and provider contact.
  - A real Last.fm account completed web authorization through the private tailnet backend; adaptive polling returned the active track through sync and the v0.1.4 plugin rendered it in game.

**Exit:** Private mode provides reliable local listening state without unbounded upstream traffic.

## Phase 4 — public map presence

_Status: complete; automated and disposable durable-stack validation passed_

- [x] Publish only the authenticated user's character and supported location identifiers.
- [x] Build shared time-bounded public snapshots by location scope.
- [x] Add opaque snapshot versioning and snapshot cache metrics.
- [x] Match snapshot identities against loaded player objects.
- [x] Render only matched players within 8 yalms by default.
- [x] Prevent global presence enumeration and reject client-authored track metadata.
- [x] Test crowded maps, duplicate names, world travel, instances, stale presence, and malicious payloads.
  - Automated coverage bounds snapshots at 500 entries, isolates instance/location scopes, removes expired/private publication, reuses versions, rejects forged track fields, retains strict name/home-world matching, and validates plugin snapshot retention/expiry/fail-closed behavior.
  - The disposable PostgreSQL/Redis stack verifies linked Public publication, shared snapshot TTLs, and immediate Private removal without exposing database/cache ports.

**Exit:** multiple clients in one location reuse shared public data and receive correct nearby cards.

## Phase 5 — Custom Relays

_Status: complete; automated and disposable durable-stack validation passed_

- [x] Implement Relay ownership, membership, creation quotas, and deletion.
- [x] Implement hashed, expiring, single-use invitations.
- [x] Implement join, leave, owner kick, removal restrictions, and cache invalidation.
- [x] Implement Custom visibility with membership validation and a maximum selected-Relay count.
- [x] Build shared Relay/location snapshots with authorization on every read.
- [x] Add transactional, authorization, race, quota, and abuse tests.
  - PostgreSQL transactions and unique constraints protect creation, membership, invitation consumption, kicks, leaves, and deletion; memory-mode races and authorization paths have API coverage.
  - Membership revisions are revalidated around every Custom snapshot read, and kick/leave removes Redis publication plus cached Relay/location material immediately.
  - The disposable PostgreSQL/Redis stack verifies hashed invitation persistence and shared Custom snapshots without publishing database/cache ports.

**Exit:** only current Relay members can publish to or read that Relay; kicks take effect immediately.

## Phase 6 — final UX and visual design

_Status: active refinement; post-v0.1.28 Relay and playing-state fixes await in-game confirmation_

This phase is intentionally collaborative with the product owner.

- [x] Replace placeholder onboarding with account-link setup and clear states.
  - First use opens a brief, plain-language welcome with direct Last.fm linking, a GitHub link, and a skip option. Returning users go straight to the Account-first settings window with browser-link progress, persistent manual reopen/copy fallbacks, failure, duty-suspension, connected, and confirmed disconnect states.
  - `/xivfm` and Dalamud's configuration button open settings directly after onboarding.
  - The invited public test endpoint is the normal default and requires no manual URL or development toggle. `/xivfm dev` reveals session-only Diagnostics with explicit loopback/private-test server selection for unreleased server builds without weakening normal URL validation.
- [x] Replace the fixed standing-height card offset with the game's current pose-aware nameplate world position.
  - The read-only native boundary and safety review are recorded in [`ADR 0001`](adr/0001-pose-aware-nameplate-anchor.md). Product-owner testing with mock cards accepted representative races, character heights, standing and alternate poses, and different nearby-player counts.
- [x] Design Account, Overlay, Privacy, Custom Relays, and Diagnostics settings.
  - The accepted settings use a restrained FFXIV-style charcoal surface system, consistent spacing and rounding, an Account-first hierarchy, direct privacy choices, distinct status tones, and an advanced Diagnostics tab hidden behind the session-only `/xivfm dev` command. The settings bounds are 30% smaller with responsive choice cards and account actions. A native server-info-bar shortcut provides immediate card visibility control without opening settings, while Overlay can independently hide and size the local card separately from other players’ cards. Custom Relay interaction covers creation, direct invitation acceptance, Privacy-owned audience selection, leave, and owner management for names, invitations, members, and deletion.
  - v0.1.21 in-game acceptance confirmed onboarding, account link/disconnect/relink, opacity, and settings behavior; v0.1.26 accepted the streamlined Privacy and Relay flow. The Unicode note, Bard icon, and bracketed label were rejected in-game; the current shortcut uses `.FM`, default server-bar yellow while visible and red while hidden. The disconnect action is inline with an outlined danger treatment.
- [x] Automatically select each newly created or joined Relay and activate Custom visibility.
  - The explicit create/join action guarantees that Relay remains selected even at the five-audience limit by replacing the oldest selection.
- [x] Replace the separate Relay management action with an expandable information table.
  - Each group row summarizes access and member count. Its disclosure arrow opens creation/update metadata, membership options, and owner-only invitation/member management directly.
- [x] Finalize the card's visual design: typography, sizing, spacing, conditional artwork layout, and surface treatment.
  - Product-owner refinement established the final visual baseline: content-sized up to 297×75.2 px with uniform 10 px outer padding, 55.2×55.2 conditional artwork explicitly centered with no reserved gap or fallback when unavailable, a 10 px artwork-to-text gap, bottom-aligned 20%-larger close-set typography, a slow seamless leftward marquee for overflowing title text and three-dot truncation for overflowing artist text, a configurable FFXIV-style charcoal surface defaulting to 60% opacity, independent 50–150% local/other-player scaling, no plugin/provider label, and a 0.4-yalm world-space safety height. The SVG records the maximum-width artwork layout.
  - The bounded background texture pipeline retires covers no longer referenced by the snapshot and retries transient loads with backoff; listening-state changes request an immediate card snapshot refresh.
  - Last.fm artwork is disabled by default in code. The XIV.fm deployment explicitly enables image mapping, and by owner decision (2026-11-28) it stays enabled for the public release.
- [x] Render listening cards only while a synchronized track is playing.
  - Not-playing, unavailable, and unlinked states remain visible in settings and diagnostics but create no local or remote status-placeholder card. Developer mock cards remain an explicit diagnostics-only placement tool.
- [x] Add distance-responsive remote card sizing and deliberate track-link interaction.
  - Other players’ cards stay at their configured size through 2 yalms, then shrink smoothly toward 65% at the selected render limit while preserving the 50% absolute readability floor. Cards remain mouse-transparent unless Alt is held; interactive cards provide immediate hover feedback and open only validated Last.fm HTTPS links.
- [x] Complete card motion, legibility, UI-scale, obstruction, and broader in-game validation for the current prerelease scope.
  - Cards deliberately follow projected nameplates without delayed motion. Full HD and HD were accepted at default UI scale; HD can optionally use the independent card-size controls. Mock-card testing covered representative races, poses, and nearby-player counts. Duty entry/exit was validated separately.
  - Controller-specific navigation and a broader hardware matrix are deferred to the private alpha rather than blocking the approved design.
- [x] Add preview tools without mixing them into production state.
  - Developer-only remote mock cards exercise the real renderer without publishing production presence.
- [x] Conduct privacy copy and consent review collaboratively through the accepted Account, Privacy, and Custom Relay flows.

**Exit:** behavior is stable and the approved design is implemented without changing core contracts.

## Phase 7 — production readiness and rollout

- [x] Build a pinned non-root ARM64 image. The live API runs a digest-pinned ARM64 image as the non-root `app` user (verified 2026-11-30).
- [x] Add reviewed Compose/Caddy definitions in the infrastructure repository. The XIV.fm stack is tracked in `platis/oracle-dev` under `stacks/xivfm` since 2026-11-30.
- [x] Configure secrets outside Git, HTTPS, alerts, and rollback. Off-site backups and restore tests are out of scope by owner decision (2026-11-28): the service holds no important data, and a lost database means users link again. Since 2026-11-30 the server's Gatus status page alerts a Discord channel when the public API, PostgreSQL, Redis, or Last.fm polling fails. An external monitor for a full server outage (planned: UptimeRobot on `/health/ready`) is deferred until after launch by owner decision (2026-11-30).
- [x] Load-test 100 guaranteed worst-case active listeners, 200 expected mixed-use linked users, and at least 1,000 concurrent plugin sessions. Done 2026-11-28 and re-run 2026-11-30 (`docs/load-test.md`): every threshold passed and the request ceiling held.
- [x] Meet the 30-second track-change target at 200 accounts. Owner decision (2026-11-30): budget raised to Last.fm's last published 5 requests/second, not-playing accounts checked every 60 s, playing accounts first under congestion. Load test p95 28.3 s.
- [x] Validate that the global Last.fm budget cannot be exceeded under reconnects, retries, or manual actions. Done 2026-11-30 with `scripts/budget-test.sh` (`docs/load-test.md`): resync storms, visibility flips, a link flood from 50 addresses, Redis and API restarts and a full Last.fm failure peaked at 4.96 requests/s over 5 minutes.
- [x] ~~Obtain and record Last.fm confirmation for the planned public user/request volume.~~ Dropped by owner decision (2026-11-28): Last.fm will not be contacted before launch. The internal ceiling (5 requests/second since 2026-11-30) stays the only limit, so the load test must show it holds.
- [ ] Complete security, privacy, Dalamud policy, dependency, and operational reviews. First pass done 2026-11-30:
  - Fixed: .NET runtime 10.0.9 → 10.0.15 with matching EF Core/Npgsql patches; artwork limited to Last.fm's image servers (`lastfm-img.freetls.fastly.net`, `lastfm.freetls.fastly.net`; v0.1.41 wrongly allowed only the second, fixed in v0.1.42); user-facing [`PRIVACY.md`](../PRIVACY.md).
  - Open: the server trusts the character name and location the plugin reports, so anyone with a linked account can place their card over another player. The fix is required XIVAuth character verification ([`xivauth.md`](xivauth.md)), planned after the public MVP test; the MVP test runs with this risk accepted (owner decision, 2026-11-30).
  - Open: an incident page (revoked key, leaked credential, database loss, rollback); pin GitHub Actions to commit SHAs.
  - Accepted: link-session takeover by a victim approving an attacker's link (confirmation code declined 2026-11-25).
  - Fine: secret handling, per-account authorization, rate limits, input bounds, no secrets in public history, no known vulnerable packages, Dalamud restrictions.
- [ ] Run a private alpha, staged beta, and measured release.

**Exit:** production SLOs, privacy, capacity, incident response, and rollback are verified.

## Reliability step 1 (2026-11-25)

- [x] Keep nearby cards visible while a shared snapshot is replaced.
- [x] Retry serializable PostgreSQL conflicts in Relay changes and account linking.
- [x] Keep Last.fm polling and the API alive through transient Redis failures.
- [x] Apply anonymous rate limits per client behind the reverse proxy.
- [x] Recover sync after losing membership in a selected Relay.
- [x] Stop showing the last local track when syncs keep failing.
- [x] Run PostgreSQL, Redis, and container tests in CI.

## Immediate next steps

1. Validate automatic Custom selection after join (after create: confirmed in game with v0.1.42 on 2026-11-30), the disclosure-table management flow, and playing-only card visibility in game.
2. Reconfirm the final independent card-size controls and `.fm` server-info-bar states (lowercase `.fm`, grey while hidden since v0.1.43), then close Phase 6.
3. Defer manual multi-account social testing to the private alpha; existing automated and disposable-stack coverage remains the current acceptance basis.
4. Continue Phase 7 production hardening. The load test has passed; public rollout is not gated on Last.fm approval (owner decision, 2026-11-28) or on an external server-outage monitor, which follows after launch (owner decision, 2026-11-30).
