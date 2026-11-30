# Load test

`scripts/load-test.sh <results-directory>` runs the server in a disposable Docker stack (API, PostgreSQL, Redis, a fake Last.fm and k6) on one internal network with no published ports. It cannot reach production or the real Last.fm. The API reaches the fake through `XIVFM_LASTFM_API_BASE_URL`, which the API accepts only in Development and refuses to start with otherwise. The API uses the production container limits. `DURATION_SECONDS` sets the run length (default 900).

The fake Last.fm (`tests/load/fake_lastfm.py`) marks half of the accounts as playing, changes each playing account's track every 180 seconds, and records every request it receives. The k6 script (`tests/load/sync.js`) runs each virtual user as one plugin installation and follows the server's `nextSyncAfterSeconds` and the plugin's failure backoff.

## Scenario

200 linked accounts (100 playing, 100 not playing) and 1,000 plugin installations, all starting within five seconds, in five phases:

| Phase | Start | Fake Last.fm behavior |
|---|---|---|
| healthy | 0:00 | normal |
| degraded | 6:00 | half of requests fail, each takes 2 s |
| outage | 9:03 | 503 for everything |
| recovery | 11:04 | normal |
| restart | 12:11 | normal, API container restarted |

## Results (2026-11-28)

All thresholds passed except track-change latency.

| Measure | Result | Threshold |
|---|---|---|
| Sync requests | 178,642 (197/s) | |
| Sync p95 / p99 latency | 22.8 ms / 93.0 ms | < 500 ms / < 1,500 ms |
| Worst phase p95 (restart) | 50.1 ms | < 1,500 ms |
| Failed syncs, healthy, degraded, outage, recovery | 0% | < 1% |
| Failed syncs, restart phase | 1.37% | < 5% |
| Stale listening state, healthy | 0.25% | < 5% |
| Playing listeners shown a track, healthy | 92.7% | > 90% |
| Playing listeners shown a track, outage | 100% (last cached track) | > 0% |
| API health after the run | healthy | healthy |
| Track change reaches plugin, healthy p50 / p95 | 26.7 s / 52.0 s | p95 < 30 s (failed) |

Requests to the fake Last.fm:

| Window | Peak average rate |
|---|---|
| 5 minutes | 3.52 requests/s |
| 1 minute | 3.6 requests/s |
| 10 seconds | 4.1 requests/s |
| 1 second | 10 (startup burst) |

The 3.5 requests/second ceiling held over sustained windows. The token bucket (7 tokens refilled every 2 seconds) allows short bursts above it.

## Track-change latency is limited by the request budget

Each account was polled about every 57 seconds (p50; p95 68 s), not every 15 or 20 seconds. Polling 100 playing accounts every 15 s and 100 not-playing accounts every 20 s needs about 11.7 requests/s, more than three times the 3.5 requests/s ceiling. The scheduler therefore spreads the budget across all active accounts. The poll interval is about the number of active accounts divided by 3.5, and that interval sets track-change latency.

At 3.5 requests/s the 30-second target holds only up to roughly 50 to 60 concurrently active accounts. Beyond that, freshness degrades linearly, as `docs/lastfm-compliance.md` says it may. With 100 playing accounts the target cannot be met even if not-playing accounts were never polled (100 / 3.5 ≈ 29 s per poll before sync delay).

Ways to improve latency, which need an owner decision:

- Poll playing accounts ahead of not-playing ones when the budget is congested. This helps mixed use but does not meet 30 s at 100 playing accounts.
- Accept budget-bound freshness above about 50 active accounts and change the stated target.
- Raise the internal ceiling. It is an XIV.fm safety margin, not a provider quota (`docs/lastfm-compliance.md`).
