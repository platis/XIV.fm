# XIV.fm agent instructions

Read `README.md` and the docs relevant to your change. Keep docs, `PRIVACY.md` and `CHANGELOG.md` in step with behavior.

## Product rules

- The name is always `XIV.fm`: branding, assembly and internal plugin name, and root namespace.
- Visibility is only Private, Public, and Custom Relays. A Relay has one owner and members, with no other roles.
- Public presence is scoped by world, territory, map and instance, and served from shared, short-lived snapshots. Distance filtering (default 8 yalms) happens in the plugin.
- While bound by duty, the plugin renders no cards and makes no XIV.fm requests.
- `/v1/sync` never carries duty state, coordinates, object IDs, or client-written track data.
- Installation credentials are issued only after Last.fm account-link proof. Never add an unauthenticated way to get one.
- Last.fm calls go through the shared, Redis-backed request budget (5/s), are cached and single-flight, and are never started unbounded from an HTTP handler. Check changes with `scripts/budget-test.sh`.
- Accounts, devices and Relays live in PostgreSQL; expiring presence in Redis. Neither publishes a host port. In-memory stores and development credentials are test scaffolding only.
- Cards stay anchored above nameplates and follow `docs/design/card-v1.svg`. Settings design is decided with the owner.
- Only Last.fm image servers are allowed for covers, only Last.fm for track links, and only Ko-fi for the developer card link — on both server and plugin.

## Engineering rules

- Keep domain and application code independent of Dalamud, ImGui, ASP.NET Core, storage and Last.fm.
- UI rendering reads immutable state and never does network work.
- Use typed Dalamud APIs; reading game memory needs an approved ADR.
- Add or update tests with behavior changes. Treat contracts, privacy, authorization, quotas and migrations as product behavior; contract changes are additive and update `docs/openapi/v1.openapi.json`.
- Never commit credentials, `.env` files, runtime data or Dalamud distributions.

## Commands

```bash
export PATH="$HOME/.dotnet:$PATH"
export DALAMUD_HOME=/srv/cache/dalamud/api15
./scripts/check.sh            # before any commit
./scripts/test-durable.sh     # also for server storage changes
./scripts/test-containers.sh  # also for server storage changes
```

## Deploying and releasing

- Deploy or release only when the owner asks. For the server, follow `/srv/projects/infrastructure/PLAN.md` and its `AGENTS.md`: build the image from a commit, deploy the API alone so PostgreSQL and Redis keep running, and record it in `PLAN.md`.
- Plugin releases follow `docs/releasing.md`. Group changes into one release rather than releasing every small fix.
