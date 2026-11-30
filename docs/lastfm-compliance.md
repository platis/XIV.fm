# Last.fm API compliance review

_Status: reviewed 2026-07-19; on 2026-11-28 the owner removed the provider-confirmation gate and kept artwork enabled (see Owner decisions)_

Sources reviewed:

- [Last.fm API Terms of Service](https://www.last.fm/api/tos)
- [Last.fm API introduction](https://www.last.fm/api/intro)
- [`user.getRecentTracks`](https://www.last.fm/api/show/user.getRecentTracks)

This is an engineering review, not legal advice.

## Implemented constraints

- XIV.fm uses Last.fm data only for its non-commercial plugin feature. Commercial use is prohibited unless Last.fm grants a separate agreement.
- The server uses the documented API and does not scrape Last.fm.
- Users explicitly prove control of their Last.fm account. The temporary provider session key is discarded immediately after proof because polling is read-only.
- The plugin attributes listening data to Last.fm. `/xivfm lastfm` opens the current Last.fm track page, or the linked user profile when no track URL is cached. Holding Alt and clicking a listening card opens only server-supplied HTTPS links whose normalized host is `last.fm` or one of its subdomains.
- Last.fm's reviewed terms expressly exclude images/artwork, so artwork ingestion is disabled by default in code. The XIV.fm deployment explicitly sets `XIVFM_LASTFM_ARTWORK_ENABLED=true` to map the largest safe HTTPS image, and by owner decision this continues for the public release. The generic plugin texture pipeline remains bounded regardless of source.
- Listening observations have a 15-minute TTL, no history is retained, and the cache is far below the terms' current 100 MB reasonable-usage cap.
- Polling is cached and account-normalized: installations share one logical stream. To meet the product's overlay-latency target, playing targets 15 seconds, online accounts with nothing playing target 60 seconds, and offline accounts stop after heartbeat expiry. When the budget is congested, playing accounts keep priority. The shared 5 requests/second budget remains authoritative, so provider contention or failure may extend freshness rather than exceed the safety ceiling.
- Every Last.fm request uses the shared 5 requests/second token bucket (burst of 5). Durable replicas coordinate the bucket and per-account poll leases through Redis. Backoff and circuit breaking reduce traffic during provider failures.
- XIV.fm does not scrobble, write to Last.fm, sublicense provider data, expose arbitrary-username proxying, or retain a listening history.

## Public-use gate

Last.fm does not publish a guaranteed numeric allowance in the reviewed terms. It reserves discretion to limit request volume or users served and directs higher-volume or commercial users to `partners [at] last [dot] fm`.

The terms (section 4.4, re-read 2026-11-30) say only that Last.fm sets and enforces limits at its discretion. XIV.fm uses 5 requests/second, the limit Last.fm used to publish (per originating IP, averaged over 5 minutes), by owner decision on 2026-11-30. It runs at that limit with no extra margin, and is not a provider-granted quota.

## Owner decisions (2026-11-28)

The previous gate required written Last.fm confirmation before public rollout. The owner replaced it:

- **No provider contact before launch.** XIV.fm is a non-commercial passion project; Last.fm will not be contacted first.
- **Artwork stays enabled** for the public release.
- **Accepted risk:** the reviewed terms exclude artwork regardless of commercial intent, and Last.fm may limit or revoke the API key at its discretion. A revoked key stops all listening sync, not only covers.
- **Mitigations:** keep traffic under the 5 requests/second ceiling (verified by the Phase 7 load test), keep Last.fm attribution and links, and use `XIVFM_LASTFM_ARTWORK_ENABLED=false` plus an API-only recreation as the artwork off switch if Last.fm objects.

The pre-decision copies of these documents are kept outside the repository under `/srv/backups/xivfm/docs-before-launch-decisions-20261128T064614Z`.

The terms, privacy policy, branding resources, and API response cache headers must be reviewed again immediately before rollout because Last.fm may update them.
