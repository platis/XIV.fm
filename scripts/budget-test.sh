#!/usr/bin/env bash
# Checks that misbehaving plugins, relink floods, restarts and Last.fm failures never push XIV.fm past its
# global Last.fm budget. Uses the same disposable stack and fake Last.fm as load-test.sh; nothing touches
# production or the real Last.fm. Results are written to the directory given as the first argument.
# Pass: no 5-minute window holds more than 1,500 Last.fm requests (5/s), plus one burst of 5 for each time
# Redis loses the budget key.
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
results_dir="$(realpath -m "${1:?usage: budget-test.sh <results-directory>}")"
duration="${DURATION_SECONDS:-900}"
mkdir -p "$results_dir"

data_dir="$(mktemp -d)"
mkdir "$data_dir/results"
chmod 0777 "$data_dir/results"
project="xivfm-budget-$$"
env_file="$data_dir/env"
printf 'POSTGRES_PASSWORD=%s\nLOAD_DATA_DIR=%s\nDURATION_SECONDS=%s\nK6_SCRIPT=budget.js\nTRUSTED_PROXY_NETWORKS=%s\n' \
    "$(openssl rand -hex 24)" "$data_dir" "$duration" "10.0.0.0/8,172.16.0.0/12,192.168.0.0/16" >"$env_file"
chmod 600 "$env_file"

compose=(docker compose --project-name "$project" --env-file "$env_file" -f "$repository_root/tests/load/compose.load.yaml")
cleanup() {
    "${compose[@]}" logs --no-color api >"$results_dir/api.log" 2>&1 || true
    "${compose[@]}" --profile run down --volumes --remove-orphans >/dev/null 2>&1 || true
    docker image rm "${project}-api:latest" >/dev/null 2>&1 || true
    [[ -n "${sampler_pid:-}" ]] && kill "$sampler_pid" 2>/dev/null || true
    rm -rf "$data_dir"
}
trap cleanup EXIT

log() { printf '%s %s\n' "$(date -u +%H:%M:%S)" "$*" | tee -a "$results_dir/timeline.txt"; }
fake() {
    "${compose[@]}" exec -T fake-lastfm python -I -c \
        "import sys, urllib.request; d = sys.argv[2].encode() if len(sys.argv) > 2 else None; r = urllib.request.Request('http://127.0.0.1:8080' + sys.argv[1], data=d, headers={'Content-Type': 'application/json'}); print(urllib.request.urlopen(r).read().decode())" \
        "$@"
}

# 200 linked Last.fm accounts and 1,000 installations (five per account); even accounts are playing.
python3 -I - "$data_dir" <<'PY'
import hashlib, json, secrets, sys, uuid
out = sys.argv[1]
accounts = [str(uuid.uuid4()) for _ in range(200)]
installations, sql = [], ["begin;"]
for n, account in enumerate(accounts):
    sql.append(f"insert into lastfm_accounts (account_id, canonical_name, normalized_name, created_at) values ('{account}', 'LoadUser{n}', 'LOADUSER{n}', now());")
for i in range(1000):
    credential = secrets.token_urlsafe(32)
    digest = hashlib.sha256(credential.encode()).hexdigest().upper()
    n = i % 200
    sql.append(f"insert into installation_credentials (installation_id, account_id, credential_hash, created_at) values ('{uuid.uuid4()}', '{accounts[n]}', '{digest}', now());")
    installations.append({"credential": credential, "playing": n % 2 == 0, "relayKey": str(uuid.uuid4())})
sql.append("commit;")
open(f"{out}/seed.sql", "w").write("\n".join(sql))
json.dump(installations, open(f"{out}/installations.json", "w"))
PY

log "building and starting the disposable stack"
"${compose[@]}" up --build --detach --wait api >"$results_dir/compose-up.log" 2>&1
for service in api postgres redis fake-lastfm; do
    bindings="$(docker inspect --format '{{json .HostConfig.PortBindings}}' "$("${compose[@]}" ps -q "$service")")"
    [[ "$bindings" == '{}' || "$bindings" == 'null' ]] || { echo "$service published a host port" >&2; exit 1; }
done
"${compose[@]}" exec -T postgres psql -q --username xivfm --dbname xivfm --set ON_ERROR_STOP=1 <"$data_dir/seed.sql"
log "seeded 200 accounts and 1000 installations"

: >"$results_dir/resources.csv"
(
    while sleep 10; do
        docker stats --no-stream --format "$(date -u +%H:%M:%S),{{.Name}},{{.CPUPerc}},{{.MemUsage}}" \
            $("${compose[@]}" ps -q api postgres redis fake-lastfm) >>"$results_dir/resources.csv" 2>/dev/null || true
    done
) &
sampler_pid=$!

log "phase steady: 1000 plugins follow the server's sync hints"
"${compose[@]}" --profile run run --rm --no-deps -T k6 >"$results_dir/k6.log" 2>&1 &
k6_pid=$!

phase() { sleep "$1"; log "$2"; }
{
    step=$((duration * 20 / 100))
    phase "$step" "phase storm: every plugin resyncs every second and toggles visibility"
    phase "$step" "phase links: 50 users on separate addresses link Last.fm accounts back to back"
    phase "$step" "phase restarts: Redis restarted (budget key lost), then the API"
    "${compose[@]}" restart redis >/dev/null
    log "Redis restarted"
    sleep 20
    "${compose[@]}" restart api >/dev/null
    log "API restarted"
    phase $(( step / 2 > 20 ? step / 2 - 20 : 0 )) "phase restarts: every Last.fm request now fails at once"
    fake /control '{"error_rate": 1.0, "latency_ms": 0, "down": false}' >/dev/null
    phase $((step - step / 2)) "phase combined: storm and link flood together, Last.fm healthy"
    fake /control '{"error_rate": 0, "latency_ms": 0, "down": false}' >/dev/null
} &
phases_pid=$!

k6_status=0
wait "$k6_pid" || k6_status=$?
wait "$phases_pid" || true
log "k6 finished with exit code $k6_status"

fake /stats >"$results_dir/fake-lastfm-stats.json"
cp "$data_dir/results/k6-summary.json" "$results_dir/" 2>/dev/null || true
"${compose[@]}" exec -T api bash -c "exec 3<>/dev/tcp/127.0.0.1/8080; printf 'GET /health/status HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n' >&3; cat <&3" \
    >"$results_dir/health-after.txt" 2>&1 || true

# One Redis restart lets the recreated budget start with a full burst of 5.
budget_status=0
python3 -I - "$results_dir/fake-lastfm-stats.json" <<'PY' || budget_status=$?
import json, sys
stats = json.load(open(sys.argv[1]))
limit = 1500 + 5
peak = stats["peak_300s_requests"]
print(f"Last.fm requests: total {stats['total_requests']}, by method {stats['methods']}")
print(f"busiest 5 minutes: {peak} requests ({peak / 300:.3f}/s), limit {limit}")
print(f"busiest minute: {stats['peak_60s_requests']} ({stats['peak_60s_requests'] / 60:.2f}/s), busiest second: {stats['peak_1s']}")
sys.exit(0 if peak <= limit else 1)
PY
log "budget check exit code $budget_status; k6 exit code $k6_status"
exit "$budget_status"
