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

## Results

| Measure | 2026-11-28 | 2026-11-30 | Threshold |
|---|---|---|---|
| Budget | 3.5/s | 5/s | |
| Not-playing poll interval | 20 s | 60 s, playing first | |
| Sync p95 / p99 latency | 22.8 / 93.0 ms | 25.7 / 99.8 ms | < 500 / < 1,500 ms |
| Worst phase p95 (restart) | 50.1 ms | 58.2 ms | < 1,500 ms |
| Failed syncs outside restart | 0% | 0% | < 1% |
| Failed syncs, restart phase | 1.37% | 1.26% | < 5% |
| Stale listening state, healthy | 0.25% | 0% | < 5% |
| Playing listeners shown a track, healthy | 92.7% | 94.4% | > 90% |
| Playing listeners shown a track, outage | 100% | 100% | > 0% |
| Track change reaches plugin, healthy p50 / p95 | 26.7 / 52.0 s (failed) | 15.7 / 28.3 s | p95 < 30 s |
| Poll gap per account p50 / p95 | 56.6 / 68.0 s | 27.1 / 114.4 s | |
| Last.fm requests, busiest 5 minutes | 3.52/s | 5.007/s | |
| Last.fm requests, busiest 1 minute | 3.6/s | 5.08/s | |

Both runs ended with the API reporting healthy. The 2026-11-30 run passed every threshold.

## Request budget

Polling 100 playing accounts every 15 s and 100 not-playing accounts every 20 s needs about 11.7 requests/s, so on 2026-11-28 the 3.5/s budget stretched every account to about 57 s and track changes missed the 30-second target.

On 2026-11-30 the owner raised the budget to Last.fm's last published limit (5 requests per second per originating IP, averaged over 5 minutes) and asked to stop spending it on accounts with nothing playing. Offline accounts were already not polled: an account is scheduled only while its plugin keeps syncing. Online accounts with nothing playing are now checked every 60 s, because a check is the only way to notice that someone started playing. When the budget is short, the account most overdue relative to its own interval goes first, and accounts with no observation yet go first of all. Demand at 200 accounts drops to about 8.3 requests/s, and the budget goes mostly to playing accounts.

The 5/s run used a burst of 5 on a 5/s refill, which allows 1,505 requests in a 5-minute window, and the busiest window reached 5.007/s. The refill is now 4.95/s, which caps any 5-minute window at about 4.97/s. The 1-second peak of 10 requests is the startup burst crossing a second boundary.

At about 5 requests/s, track changes stay within 30 s up to roughly 75 playing accounts if nothing else needs polling. Past that, freshness degrades in proportion to demand rather than exceeding the budget.

## Budget test

`scripts/budget-test.sh <results-directory>` uses the same disposable stack to check that nothing pushes XIV.fm past its Last.fm budget. The fake Last.fm also answers `auth.getSession`, so account linking is counted. 1,000 installations of 200 accounts run through five 3-minute phases, and 50 extra users on separate forwarded addresses link Last.fm accounts back to back in two of them:

| Phase | What happens |
|---|---|
| steady | plugins follow the server's sync hints |
| storm | every plugin resyncs every second as if just reconnected, flipping Public/Private each time |
| links | the 50 users start and approve links back to back |
| restarts | Redis restarts (the budget key is lost), then the API; halfway through, every Last.fm request fails |
| combined | storm and link flood together, Last.fm healthy |

It passes if no 5-minute window holds more than 1,505 Last.fm requests: 1,500 (5/s) plus the one burst of 5 the recreated budget allows after the Redis restart.

### Result (2026-11-30)

| Measure | Result |
|---|---|
| Last.fm requests, busiest 5 minutes | 1,488 (4.96/s), limit 1,505 |
| Last.fm requests, busiest minute / second | 300 (5.00/s) / 9 |
| Rate by phase | steady 4.84/s, storm 4.95/s, links 4.95/s, restarts 4.52–4.95/s, combined 4.93/s |
| Requests by method | 4,036 `user.getRecentTracks`, 435 `auth.getSession` |
| Links | 1,500 started, 422 completed; 1,612 starts refused by the per-address limit; 1,078 refused because the budget queue was full or Last.fm was failing |
| API after the run | healthy |

Resyncing, visibility changes and reconnects add no Last.fm requests: polling depends only on which accounts are online, and each account has one poll lease. Account linking and polling share the same budget. When more than 20 requests are already waiting, new ones are refused instead of queued, so a link flood makes links and polls fail without raising the rate. A failed Last.fm request is retried only after a randomized backoff that doubles with each failure (up to 5, 10, 20 s and so on), and the retry also passes the budget. If Redis is unreachable, no Last.fm request is sent. The Last.fm HTTP clients do not follow redirects, so every request that reaches Last.fm has passed the budget.
