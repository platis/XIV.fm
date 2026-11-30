# Character verification with XIVAuth (planned)

_Status: planned after the public MVP test (owner decision, 2026-11-30)._

## Problem

The server trusts the character name, home world and location the plugin reports. Anyone with a linked Last.fm account can call the API directly and place their card over another player. The plugin's code is public and runs on the player's PC, so direct API calls can't be prevented; the server has to verify the claims instead.

## Decision

Character ownership is verified through [XIVAuth](https://xivauth.net/) and is required during setup, like the Last.fm link.

- XIVAuth verifies ownership with a Lodestone code and returns the user's verified characters over OAuth2 (authorization code with PKCE).
- The server stops trusting the character the plugin names. The plugin only says which of the account's verified characters is active; the server uses the stored name and home world.
- Location stays client-reported. With a verified character, a false location only places the user's own card where their character isn't, so nobody sees it.
- Scripts calling the API for the user's own character remain possible and harmless.

## Behavior

- **Setup:** link Last.fm, then verify the character through XIVAuth. A pending screen covers the Lodestone code delay (one integration reports up to an hour) and completes on its own.
- **Alts:** each character is verified once. An unverified alt shows no card to others and offers *Verify this character*. Whether it may still use Private mode is open (recommended: yes).
- **One owner per character:** a character belongs to at most one XIV.fm account. A newer XIVAuth verification by another account moves it. Characters are keyed by Lodestone ID, so renames and world transfers keep working.
- **Existing testers** verify once after the change.

## Implementation outline

- Same pattern as Last.fm linking: the plugin opens the browser, XIVAuth redirects to the XIV.fm server, and the server exchanges the code. The XIVAuth client secret lives only in the server's mode-0600 environment.
- Server: migration for verified characters (Lodestone ID, name, home world, account, verified at), XIVAuth client, `/v1/sync` accepts only the account's verified characters, presence snapshots use stored identities.
- Plugin: setup step, pending state, unverified-alt handling, settings entry to verify more characters.
- Tests, `docs/api-v1.md`, `PRIVACY.md` (XIVAuth confirms the character and learns the user uses XIV.fm).

## Risks

- Harder first run: a second account plus a Lodestone code.
- Dependency: if XIVAuth is down, new setups fail; existing users keep working because XIV.fm stores its own verification record.
- XIVAuth is a small community project; its API docs say features may change, and some scopes need an access review.

## Before starting

- The owner registers XIV.fm in the XIVAuth developer portal and confirms which scope returns verified characters.
- Decide Private mode for unverified alts.
- Likely the first feature of the new public repository (see the repository reset plan).
