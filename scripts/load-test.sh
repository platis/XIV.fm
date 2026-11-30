#!/usr/bin/env bash
# Runs the XIV.fm load test against a disposable stack and a fake Last.fm. Nothing touches production
# or the real Last.fm. Results are written to the directory given as the first argument.
set -Eeuo pipefail

repository_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
results_dir="$(realpath -m "${1:?usage: load-test.sh <results-directory>}")"
duration="${DURATION_SECONDS:-900}"
mkdir -p "$results_dir"

data_dir="$(mktemp -d)"
mkdir "$data_dir/results"
chmod 0777 "$data_dir/results"
project="xivfm-load-$$"
env_file="$data_dir/env"
printf 'POSTGRES_PASSWORD=%s\nLOAD_DATA_DIR=%s\nDURATION_SECONDS=%s\n' \
    "$(openssl rand -hex 24)" "$data_dir" "$duration" >"$env_file"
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

log "phase healthy: 1000 plugins start within five seconds"
"${compose[@]}" --profile run run --rm --no-deps -T k6 >"$results_dir/k6.log" 2>&1 &
k6_pid=$!

phase() { sleep "$1"; log "$2"; }
{
    phase $((duration * 40 / 100)) "phase degraded: half of Last.fm requests fail and each takes 2 s"
    fake /control '{"error_rate": 0.5, "latency_ms": 2000, "down": false}' >/dev/null
    phase $((duration * 20 / 100)) "phase outage: Last.fm returns 503 for everything"
    fake /control '{"error_rate": 0, "latency_ms": 0, "down": true}' >/dev/null
    phase $((duration * 13 / 100)) "phase recovery: Last.fm healthy again"
    fake /control '{"error_rate": 0, "latency_ms": 0, "down": false}' >/dev/null
    phase $((duration * 7 / 100)) "phase restart: API container restarted under load"
    "${compose[@]}" restart api >/dev/null
    log "API restarted"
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
exit "$k6_status"
