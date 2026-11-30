# Privacy

XIV.fm shows what you're listening to on Last.fm above your character, to the XIV.fm players you choose. This page explains what that takes.

## What the XIV.fm server stores

| What | Why | How long |
| --- | --- | --- |
| Your Last.fm username | To read what you're playing | Until you delete your XIV.fm account |
| Each linked device: a random ID, when it was linked, and roughly when it was last used | To keep you signed in and let you remove old devices | Until you remove the device, then 30 days |
| Your Relays and their members | To share only with the people you choose | Until you leave them, or 60 days after you delete them |
| Relay invitations (only a scrambled form of the code) | To let invited people join | Up to 7 days, then 30 days after they're used or expire |
| While you're online: your character name, home world, current zone and visibility setting | To show your card to the right players | About 1 minute after you stop playing |
| Your current track | To show it on your card | Up to 15 minutes |

## What stays on your PC

The plugin keeps your settings, your device's sign-in key, your Last.fm username and the list of players you've hidden in Dalamud's plugin settings on your PC. The hidden-players list is never sent to the server.

## What XIV.fm doesn't do

- It never asks for your Last.fm password and can't post or scrobble to your Last.fm account.
- It doesn't send your position within a zone, your chat, or anything about other players.
- It sends nothing while you're in a duty.
- It doesn't log your requests or keep your IP address (it's held in memory for about a minute to limit abuse), and it has no ads or analytics.
- It doesn't sell or share your data.

## Who sees what

- **Private:** nobody else sees your card, and you don't see other players' cards.
- **Public:** XIV.fm players on Public in the same zone, when they're near you. You see theirs too.
- **Custom:** only members of the Relays you pick, and you see theirs.
- **Relay members** see each other's Last.fm usernames and who owns the Relay.

Anyone can hide a player's card with Alt + right-click.

The developer's card has a special frame for everyone. Alt-clicking it opens their Ko-fi page in your browser; nothing happens unless you click.

## Other services

- **Last.fm:** XIV.fm reads your most recent track from Last.fm's public API. Their [privacy policy](https://www.last.fm/legal/privacy) applies to your Last.fm account.
- **Album covers:** your game downloads cover images directly from Last.fm's image servers, which can see your IP address, like any website. No other image source is used.
- **Hosting:** the XIV.fm server runs on Oracle Cloud.

## Your choices

- **Remove a device:** *Disconnect* in the plugin's Account tab, or remove it from another device's device list.
- **Delete everything:** *Delete XIV.fm account* in the Account tab. This immediately removes your account, your devices, the Relays you own and your memberships. Your Last.fm account isn't affected.

## Questions

Open an issue on [GitHub](https://github.com/platis/XIV.fm/issues).

_Last updated: 30 November 2026_
