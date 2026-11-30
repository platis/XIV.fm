// XIV.fm load test: each virtual user is one plugin installation that syncs like the real plugin.
import http from 'k6/http';
import { check, sleep } from 'k6';
import exec from 'k6/execution';
import { SharedArray } from 'k6/data';
import { Counter, Rate, Trend } from 'k6/metrics';

const base = __ENV.XIVFM_BASE_URL;
const fake = __ENV.FAKE_LASTFM_URL;
const installations = new SharedArray('installations', () => JSON.parse(open('/load/installations.json')));
const durationSeconds = Number(__ENV.DURATION_SECONDS || '900');
const relayCount = 10;
const relaySize = 10;

const syncLatency = new Trend('xivfm_sync_latency', true);
const syncFailed = new Rate('xivfm_sync_failed');
const statusCodes = new Counter('xivfm_status');
const trackChangeDelay = new Trend('xivfm_track_change_delay_seconds');
const playingSeen = new Rate('xivfm_playing_listener_sees_track');
const staleSeen = new Rate('xivfm_listening_stale');

export const options = {
  setupTimeout: '180s',
  scenarios: {
    plugins: {
      executor: 'per-vu-iterations',
      vus: installations.length,
      iterations: 1,
      maxDuration: `${durationSeconds + 120}s`,
    },
  },
  thresholds: {
    xivfm_sync_failed: ['rate<0.01'],
    xivfm_sync_latency: ['p(95)<500', 'p(99)<1500'],
    // Per-phase submetrics; the phase boundaries match scripts/load-test.sh.
    'xivfm_sync_latency{phase:healthy}': ['p(95)<500'],
    'xivfm_sync_latency{phase:degraded}': ['p(95)<500'],
    'xivfm_sync_latency{phase:outage}': ['p(95)<500'],
    'xivfm_sync_latency{phase:recovery}': ['p(95)<500'],
    'xivfm_sync_latency{phase:restart}': ['p(95)<1500'],
    'xivfm_sync_failed{phase:healthy}': ['rate<0.01'],
    'xivfm_sync_failed{phase:degraded}': ['rate<0.01'],
    'xivfm_sync_failed{phase:outage}': ['rate<0.01'],
    'xivfm_sync_failed{phase:recovery}': ['rate<0.01'],
    'xivfm_sync_failed{phase:restart}': ['rate<0.05'],
    'xivfm_playing_listener_sees_track{phase:healthy}': ['rate>0.9'],
    'xivfm_playing_listener_sees_track{phase:outage}': ['rate>0'],
    'xivfm_listening_stale{phase:healthy}': ['rate<0.05'],
    // Design target: a track change reaches the plugin within 30 seconds.
    'xivfm_track_change_delay_seconds{phase:healthy}': ['p(95)<30'],
  },
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

// Matches the phase schedule in scripts/load-test.sh (40% / 20% / 13% / 7% / rest).
function phaseAt(startedAt) {
  const share = (Date.now() - startedAt) / (durationSeconds * 1000);
  if (share < 0.4) return 'healthy';
  if (share < 0.6) return 'degraded';
  if (share < 0.73) return 'outage';
  if (share < 0.8) return 'recovery';
  return 'restart';
}

function headers(credential) {
  return { Authorization: `Bearer ${credential}`, 'Content-Type': 'application/json' };
}

// Relay r is owned by installation 10r; installations 10r+1..10r+9 join it.
export function setup() {
  const relays = [];
  for (let r = 0; r < relayCount; r++) {
    const owner = installations[r * relaySize];
    const created = http.post(
      `${base}/v1/relays`,
      JSON.stringify({ name: `Load Relay ${r}`, idempotencyKey: owner.relayKey }),
      { headers: headers(owner.credential) });
    if (created.status !== 201 && created.status !== 200)
      throw new Error(`relay ${r} creation failed: ${created.status} ${created.body}`);
    const relayId = created.json('relayId');
    for (let m = 1; m < relaySize; m++) {
      const invitation = http.post(`${base}/v1/relays/${relayId}/invitations`, '{}', { headers: headers(owner.credential) });
      const member = installations[r * relaySize + m];
      const accepted = http.post(
        `${base}/v1/relay-invitations/accept`,
        JSON.stringify({ token: invitation.json('token') }),
        { headers: headers(member.credential) });
      if (accepted.status !== 200)
        throw new Error(`relay ${r} member ${m} join failed: ${accepted.status} ${accepted.body}`);
    }
    relays.push(relayId);
  }
  return { relays, startedAt: Date.now() };
}

function location(index) {
  // A third of the public players crowd one hot instance; the rest spread over 30 instances.
  if (index >= 100 && index < 250)
    return { currentWorldId: 63, territoryId: 129, mapId: 11, instanceId: 1 };
  const spot = index % 30;
  return { currentWorldId: 63 + (spot % 3), territoryId: 130 + spot, mapId: 20 + spot, instanceId: 1 };
}

function visibility(index, relays) {
  if (index < relayCount * relaySize)
    return { mode: 'custom', relayIds: [relays[Math.floor(index / relaySize)]] };
  if (index < 700)
    return { mode: 'public', relayIds: [] };
  return { mode: 'private', relayIds: [] };
}

export default function (data) {
  const index = exec.vu.idInTest - 1;
  const installation = installations[index];
  const deadline = data.startedAt + durationSeconds * 1000;
  const body = {
    pluginVersion: '0.1.40.0',
    character: { name: `Load Tester ${index}`, homeWorldId: 54 + (index % 20) },
    location: location(index),
    visibility: visibility(index, data.relays),
    knownSnapshotVersion: null,
  };
  let failures = 0;
  let lastTitle = null;

  // Spread the first sync over five seconds, like players already in game when the server comes back.
  sleep(Math.random() * 5);
  while (Date.now() < deadline) {
    const tags = { phase: phaseAt(data.startedAt) };
    const response = http.post(`${base}/v1/sync`, JSON.stringify(body), {
      headers: headers(installation.credential),
      timeout: '30s',
      tags: { name: 'sync', phase: tags.phase },
    });
    statusCodes.add(1, { status: String(response.status), phase: tags.phase });
    syncLatency.add(response.timings.duration, tags);
    const ok = response.status === 200;
    syncFailed.add(!ok, tags);

    let delay;
    if (ok) {
      failures = 0;
      const result = response.json();
      body.knownSnapshotVersion = result.locationPresence ? result.locationPresence.version : null;
      const listening = result.ownListening;
      staleSeen.add(listening.isStale === true, tags);
      if (installation.playing) {
        const track = listening.status === 'playing' ? listening.track : null;
        playingSeen.add(track !== null, tags);
        if (track && track.title !== lastTitle) {
          const changedAt = Number(track.title.split(' ').pop());
          // Ignore the first sighting: the change may have happened before this client started.
          if (lastTitle !== null && changedAt * 1000 > data.startedAt)
            trackChangeDelay.add(Date.now() / 1000 - changedAt, tags);
          lastTitle = track.title;
        }
      }
      delay = Math.min(Math.max(result.nextSyncAfterSeconds, 5), 300);
    } else {
      failures++;
      delay = Math.min(15 * 2 ** Math.min(failures - 1, 5), 300);
    }
    sleep(delay);
  }
}

export function teardown() {
  const stats = http.get(`${fake}/stats`);
  check(stats, { 'fake Last.fm stats available': r => r.status === 200 });
}
