// XIV.fm Last.fm request-budget test: plugins that misbehave and users who keep relinking must never push
// the server past the global Last.fm budget. Phases match scripts/budget-test.sh (20% each):
//   steady   - plugins follow the server's sync hints
//   storm    - every plugin resyncs every second as if freshly reconnected, toggling its visibility
//   links    - 50 users on separate addresses link Last.fm accounts back to back
//   restarts - Redis and the API restart, then every Last.fm request fails at once (retries)
//   combined - the storm and the link flood together
import http from 'k6/http';
import { sleep } from 'k6';
import exec from 'k6/execution';
import { SharedArray } from 'k6/data';
import { Counter, Rate } from 'k6/metrics';

const base = __ENV.XIVFM_BASE_URL;
const installations = new SharedArray('installations', () => JSON.parse(open('/load/installations.json')));
const durationSeconds = Number(__ENV.DURATION_SECONDS || '900');
const linkUsers = 50;

const statusCodes = new Counter('xivfm_status');
const linksCompleted = new Counter('xivfm_links_completed');
const linkFailed = new Rate('xivfm_link_failed');

export const options = {
  setupTimeout: '60s',
  scenarios: {
    plugins: {
      executor: 'per-vu-iterations',
      vus: installations.length,
      iterations: 1,
      maxDuration: `${durationSeconds + 120}s`,
      exec: 'plugin',
    },
    linkers: {
      executor: 'per-vu-iterations',
      vus: linkUsers,
      iterations: 1,
      maxDuration: `${durationSeconds + 120}s`,
      exec: 'linker',
    },
  },
  // Count-only thresholds make the summary report link outcomes per route and status.
  thresholds: {
    'xivfm_status{route:link-start,status:201}': ['count>=0'],
    'xivfm_status{route:link-start,status:429}': ['count>=0'],
    'xivfm_status{route:link-callback,status:200}': ['count>=0'],
    'xivfm_status{route:link-callback,status:400}': ['count>=0'],
    'xivfm_status{route:link-callback,status:429}': ['count>=0'],
  },
  summaryTrendStats: ['avg', 'med', 'p(95)', 'max'],
};

export function setup() {
  return { startedAt: Date.now() };
}

function phaseAt(startedAt) {
  const share = (Date.now() - startedAt) / (durationSeconds * 1000);
  if (share < 0.2) return 'steady';
  if (share < 0.4) return 'storm';
  if (share < 0.6) return 'links';
  if (share < 0.8) return 'restarts';
  return 'combined';
}

function headers(credential) {
  return { Authorization: `Bearer ${credential}`, 'Content-Type': 'application/json' };
}

export function plugin(data) {
  const index = exec.vu.idInTest - 1;
  const installation = installations[index];
  const deadline = data.startedAt + durationSeconds * 1000;
  const body = {
    pluginVersion: '0.1.40.0',
    character: { name: `Budget Tester ${index}`, homeWorldId: 54 + (index % 20) },
    location: { currentWorldId: 63, territoryId: 130 + (index % 30), mapId: 20 + (index % 30), instanceId: 1 },
    visibility: { mode: index % 2 ? 'public' : 'private', relayIds: [] },
    knownSnapshotVersion: null,
  };

  sleep(Math.random() * 5);
  while (Date.now() < deadline) {
    const phase = phaseAt(data.startedAt);
    const storming = phase === 'storm' || phase === 'combined';
    if (storming) {
      // A reconnecting plugin has no snapshot yet; a user flipping the privacy toggle changes visibility.
      body.knownSnapshotVersion = null;
      body.visibility = { mode: body.visibility.mode === 'public' ? 'private' : 'public', relayIds: [] };
    }
    const response = http.post(`${base}/v1/sync`, JSON.stringify(body), {
      headers: headers(installation.credential),
      timeout: '30s',
      tags: { name: 'sync', phase },
    });
    statusCodes.add(1, { status: String(response.status), phase });
    let delay = 15;
    if (response.status === 200) {
      const result = response.json();
      body.knownSnapshotVersion = result.locationPresence ? result.locationPresence.version : null;
      delay = Math.min(Math.max(result.nextSyncAfterSeconds, 5), 300);
    } else if (response.status === 429) {
      const retryAfter = Number(response.headers['Retry-After'] || '5');
      delay = Math.max(1, retryAfter);
    }
    sleep(storming ? 1 : delay);
  }
}

// Each linker is one user on their own address who starts a link and approves it immediately, over and over.
export function linker(data) {
  const user = exec.vu.idInTest;
  // A valid, distinct documentation address per user (VU ids continue after the plugin VUs).
  const forwarded = `198.51.${Math.floor(user / 256) % 256}.${user % 256}`;
  const deadline = data.startedAt + durationSeconds * 1000;
  while (Date.now() < deadline) {
    const phase = phaseAt(data.startedAt);
    if (phase !== 'links' && phase !== 'combined') {
      sleep(2);
      continue;
    }
    const started = http.post(`${base}/v1/account-links`, '{}', {
      headers: { 'Content-Type': 'application/json', 'X-Forwarded-For': forwarded },
      tags: { name: 'link-start', phase },
    });
    statusCodes.add(1, { status: String(started.status), phase, route: 'link-start' });
    if (started.status === 429) {
      sleep(Math.max(1, Number(started.headers['Retry-After'] || '10')));
      continue;
    }
    if (started.status !== 201) {
      linkFailed.add(true, { phase });
      sleep(2);
      continue;
    }
    // The authorization URL carries the callback, which carries the one-time state.
    let callbackPath;
    let state;
    try {
      const cb = decodeURIComponent(/[?&]cb=([^&]+)/.exec(started.json('authorizationUrl'))[1]);
      callbackPath = /^https?:\/\/[^/]+(\/[^?]+)/.exec(cb)[1];
      state = /[?&]state=([^&]+)/.exec(cb)[1];
    } catch (error) {
      linkFailed.add(true, { phase });
      sleep(2);
      continue;
    }
    const token = `${'t'.repeat(16)}${user}x${Date.now()}x${Math.random().toString(36).slice(2)}`;
    const completed = http.get(
      `${base}${callbackPath}?state=${state}&token=${encodeURIComponent(token)}`,
      { headers: { 'X-Forwarded-For': forwarded }, tags: { name: 'link-callback', phase } });
    statusCodes.add(1, { status: String(completed.status), phase, route: 'link-callback' });
    const linked = completed.status === 200;
    linkFailed.add(!linked, { phase });
    if (linked) linksCompleted.add(1, { phase });
    sleep(0.5);
  }
}
