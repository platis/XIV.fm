<p align="center"><img src="docs/images/logo-160.png" alt="XIV.fm logo" width="120"></p>

<h1 align="center">XIV.fm</h1>

XIV.fm is a Dalamud plugin for Final Fantasy XIV that shows what you're listening to on Last.fm on a small card above your character, for the friends and nearby players you choose.

<p align="center"><img src="docs/images/in-game.webp" alt="An XIV.fm listening card above a character in Final Fantasy XIV, showing take me by the hand by Oklou" width="520"></p>

It's in **beta**. Builds are prereleases from this repository, not the official Dalamud plugin list.
Thanks to mattos bahia, shadowks, fob, aerakov, Link and hellphoria for helping test the Alpha.

## Install

1. In game, open Dalamud Settings (`/xlsettings`) → **Experimental** → **Custom Plugin Repositories**.
2. Add this URL, tick it, and save:

   ```text
   https://raw.githubusercontent.com/platis/XIV.fm/main/repository/pluginmaster.json
   ```

3. Open the plugin installer (`/xlplugins`), search for **XIV.fm**, and install it.

Updates arrive through the plugin installer like any other plugin.

## Get started

<p align="center"><img src="docs/images/welcome.svg" alt="The XIV.fm welcome window with the Link Last.fm button" width="480"></p>

1. The first time, XIV.fm opens a short welcome. Choose **Link Last.fm**.
2. Your browser opens Last.fm. Approve XIV.fm there, then return to the game. If the browser didn't open, use **Open Last.fm authorization** or **Copy connection link** in the Account tab.
3. Play music with your usual Last.fm scrobbler. While a track is playing, your card appears above your character.

XIV.fm never asks for your Last.fm password and can't post to your Last.fm account. Your Last.fm profile needs to show recent listening; if it's hidden there, XIV.fm can't see what you're playing.

## Who sees your card

Choose in the **Privacy** tab. Sharing works both ways: you see the cards of the players you share with.

<p align="center"><img src="docs/images/privacy.svg" alt="The Privacy tab with Private, Public and Custom Relays choices" width="460"></p>

- **Private:** only you see your card, and you don't see anyone else's.
- **Public:** you and other XIV.fm players on Public in the same zone see each other's cards when you're near.
- **Custom:** you and the members of the Relays you pick see each other's cards.

### Relays

A Relay is a private group, such as your static, FC or friends. In the **Relays** tab:

<p align="center"><img src="docs/images/relays.svg" alt="The Relays tab with a Relay opened, showing its members and the Owner label" width="460"></p>

- **Join a Relay:** paste an invitation someone shared with you.
- **Your Relays:** open a Relay with its arrow to see its members and owner, or to leave it. Owners also rename it, create and revoke invitations, remove members, and delete it.
- **Create a Relay:** you can own up to three. Joining or creating one selects it and switches you to Custom.

Invitations work once and expire after seven days. You can share with up to five Relays at a time.

## Cards

<p align="center"><img src="docs/images/cards.svg" alt="Two XIV.fm listening cards" width="560"></p>

- Cards appear only while a track is playing, and follow characters as they move, emote or mount.
- Other players' cards show within 8 yalms by default and shrink with distance.
- **Hold Alt** to interact with cards: click to open the track on Last.fm, right-click to hide that player. Hidden players can be shown again in the **Privacy** tab. Without Alt, cards never get in the way of clicks.
- The **`.fm`** entry in the server info bar shows or hides all cards (yellow: shown, grey: hidden). Right-click it for settings.
- The **Overlay** tab has a live preview. Pick **My card** or **Other players** to adjust that card's visibility, background opacity, size and, for other players, distance.
- Cards hide and XIV.fm sends nothing while you're in a duty.

<p align="center"><img src="docs/images/overlay.svg" alt="The Overlay tab with the card preview and the opacity and size sliders" width="460"></p>

## Commands

```text
/xivfm                          Open settings
/xivfm link                     Connect Last.fm
/xivfm toggle                   Show or hide all cards
/xivfm lastfm                   Open your current track, or your Last.fm profile
/xivfm visibility private|public
/xivfm range <1-20>             Distance for other players' cards, in yalms
/xivfm status                   Print diagnostics (useful for bug reports)
```

## Good to know

- A new track usually shows within half a minute. Some scrobblers report "now playing" to Last.fm late, and XIV.fm can only show what Last.fm knows.
- Titles in a few scripts, such as simplified Chinese or some accented letters, may show as boxes: Dalamud's default font doesn't include them.
- Tracks without a cover show a placeholder.

<sub>Settings images are drawings of the plugin's windows. Album covers belong to their artists and labels.</sub>

## Privacy

[`PRIVACY.md`](PRIVACY.md) explains what XIV.fm stores, for how long, and who sees it. **Delete XIV.fm account** in the Account tab removes everything.

## Help and support

- Bugs and questions: [GitHub issues](https://github.com/platis/XIV.fm/issues). Include the output of `/xivfm status`.
- Enjoying XIV.fm? You can support it on [Ko-fi](https://ko-fi.com/kynho).

---

## For developers

The plugin (Dalamud API 15, .NET 10) talks to an ASP.NET Core server backed by PostgreSQL (accounts, devices, Relays) and Redis (presence, listening cache, Last.fm request budget). The server polls Last.fm for online accounts within a shared 5 requests/second budget; plugins sync every few seconds and receive shared, location-scoped snapshots.

```text
src/XIV.fm.Contracts/        Versioned plugin/server contracts (OpenAPI in docs/openapi)
src/XIV.fm.Plugin/           Dalamud adapter and ImGui UI
src/XIV.fm.Plugin.Core/      Dalamud-independent plugin logic
src/XIV.fm.Plugin.Network/   HTTP client
src/XIV.fm.Server.*/         API, Application, Domain, Infrastructure
tests/                       Unit, durable (PostgreSQL/Redis), contract and load tests
```

### Build and test

Requires .NET SDK 10.0.404 and the Dalamud API 15 development files. On Windows with XIVLauncher they're found automatically; elsewhere set `DALAMUD_HOME` to an extracted [Dalamud distribution](https://goatcorp.github.io/dalamud-distrib/latest.zip).

```bash
./scripts/check.sh            # formatting, lockfiles, unit tests, Release builds
./scripts/test-durable.sh     # PostgreSQL and Redis adapters (Docker)
./scripts/test-containers.sh  # containerized API (Docker)
./scripts/load-test.sh <dir>  # 15-minute load test with a fake Last.fm
./scripts/budget-test.sh <dir> # checks nothing exceeds the Last.fm budget
```

`/xivfm dev` reveals a Diagnostics tab for the current session, including mock cards on nearby players (`/xivfm mock`) for testing placement.

### Docs

- [`docs/product.md`](docs/product.md): scope and terminology
- [`docs/architecture.md`](docs/architecture.md): plugin and server design
- [`docs/api-v1.md`](docs/api-v1.md) and [`docs/relays.md`](docs/relays.md): API and Relay rules
- [`docs/plan.md`](docs/plan.md): delivery plan and open items
- [`docs/xivauth.md`](docs/xivauth.md): planned character verification
- [`docs/load-test.md`](docs/load-test.md): load and budget test results
- [`docs/lastfm-compliance.md`](docs/lastfm-compliance.md): Last.fm terms and decisions
- [`docs/releasing.md`](docs/releasing.md): release process
- [`docs/adr/`](docs/adr/): architecture decisions
- [`CHANGELOG.md`](CHANGELOG.md): release history

Server runtime details are in [`src/XIV.fm.Server.Api/README.md`](src/XIV.fm.Server.Api/README.md). Never commit the Last.fm API secret or any other credential.
