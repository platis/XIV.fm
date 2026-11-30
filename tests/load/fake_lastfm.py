"""Fake Last.fm user.getRecentTracks and auth.getSession endpoints for XIV.fm load tests.

It never contacts Last.fm. Users whose name ends in an even number are "playing"; each playing user's
track changes every TRACK_SECONDS and the title carries the change time so clients can measure how long a
change takes to reach them. GET /stats reports request rates; POST /control sets fault injection.
"""

import json
import os
import random
import re
import threading
import time
from collections import Counter, deque
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

TRACK_SECONDS = int(os.environ.get("TRACK_SECONDS", "180"))
USER_NUMBER = re.compile(r"(\d+)$")

lock = threading.Lock()
started = time.time()
requests_per_second: Counter = Counter()
users: Counter = Counter()
last_request: dict[str, float] = {}
user_gaps: dict[str, list[float]] = {}
outcomes: Counter = Counter()
methods: Counter = Counter()
recent: deque = deque(maxlen=100_000)
control = {"error_rate": 0.0, "latency_ms": 0, "down": False}


def track_for(user: str, now: float) -> dict | None:
    match = USER_NUMBER.search(user)
    number = int(match.group(1)) if match else 1
    if number % 2:
        return None
    offset = (number * 7919) % TRACK_SECONDS
    changed = int((now + offset) // TRACK_SECONDS * TRACK_SECONDS - offset)
    return {
        "name": f"Load Track {changed}",
        "artist": {"#text": f"Load Artist {number}"},
        "album": {"#text": "Load Album"},
        "url": f"https://www.last.fm/music/load/{number}/{changed}",
        "image": [{"size": "extralarge", "#text": f"https://lastfm-img.freetls.fastly.net/i/u/300x300/{number}.png"}],
        "@attr": {"nowplaying": "true"},
    }


def stats() -> dict:
    with lock:
        now = time.time()
        seconds = sorted(requests_per_second)
        peak_1s = max(requests_per_second.values(), default=0)
        counts = [requests_per_second.get(second, 0) for second in range(int(started), int(now) + 1)]
        peak_10s = peak_window(counts, 10) / 10
        peak_60s = peak_window(counts, 60)
        peak_300s = peak_window(counts, 300)
        gaps = sorted(g for values in user_gaps.values() for g in values)
        total = sum(requests_per_second.values())
        elapsed = max(1.0, (seconds[-1] - seconds[0] + 1) if seconds else 1.0)
        return {
            "total_requests": total,
            "elapsed_seconds": elapsed,
            "average_per_second": round(total / elapsed, 3),
            "peak_1s": peak_1s,
            "peak_10s_average": round(peak_10s, 3),
            "peak_60s_requests": peak_60s,
            "peak_300s_requests": peak_300s,
            "peak_300s_average": round(peak_300s / 300, 3),
            "methods": dict(methods),
            "distinct_users": len(users),
            "outcomes": dict(outcomes),
            "per_user_gap_seconds": {
                "p50": percentile(gaps, 0.5),
                "p95": percentile(gaps, 0.95),
                "max": gaps[-1] if gaps else None,
            },
            "per_second": {str(s): requests_per_second[s] for s in seconds},
            "control": dict(control),
        }


def peak_window(counts: list[int], width: int) -> int:
    """Largest number of requests in any `width` consecutive seconds."""
    best = running = 0
    for index, count in enumerate(counts):
        running += count
        if index >= width:
            running -= counts[index - width]
        best = max(best, running)
    return best


def percentile(values: list[float], fraction: float) -> float | None:
    if not values:
        return None
    return round(values[min(len(values) - 1, int(fraction * len(values)))], 2)


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, *_):
        pass

    def send_json(self, status: int, body: dict) -> None:
        payload = json.dumps(body).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)

    def do_GET(self):
        url = urlparse(self.path)
        if url.path == "/stats":
            return self.send_json(200, stats())
        if url.path == "/health":
            return self.send_json(200, {"status": "ok"})
        if url.path != "/2.0/":
            return self.send_json(404, {"error": 3, "message": "Invalid method"})

        query = parse_qs(url.query)
        method = query.get("method", [""])[0]
        user = query.get("user", [""])[0] if method != "auth.getSession" else ""
        now = time.time()
        with lock:
            requests_per_second[int(now)] += 1
            methods[method] += 1
            if user:
                users[user] += 1
                previous = last_request.get(user)
                if previous is not None:
                    user_gaps.setdefault(user, []).append(now - previous)
                last_request[user] = now
            current = dict(control)

        if current["latency_ms"]:
            time.sleep(current["latency_ms"] / 1000)
        if current["down"]:
            outcomes["down"] += 1
            return self.send_json(503, {"error": 16, "message": "Service temporarily unavailable"})
        if random.random() < current["error_rate"]:
            outcomes["error"] += 1
            return self.send_json(200, {"error": 8, "message": "Operation failed"})
        if method == "auth.getSession":
            outcomes["ok"] += 1
            token = query.get("token", ["unknown"])[0]
            return self.send_json(200, {"session": {"name": f"Linker{abs(hash(token)) % 1_000_000}", "key": "fake", "subscriber": 0}})
        if method != "user.getRecentTracks":
            return self.send_json(400, {"error": 3, "message": "Invalid method"})

        outcomes["ok"] += 1
        track = track_for(user, now)
        return self.send_json(200, {"recenttracks": {"track": [track] if track else [], "@attr": {"user": user}}})

    def do_POST(self):
        if urlparse(self.path).path != "/control":
            return self.send_json(404, {})
        length = int(self.headers.get("Content-Length", "0"))
        body = json.loads(self.rfile.read(length) or b"{}")
        with lock:
            for key in control:
                if key in body:
                    control[key] = body[key]
        return self.send_json(200, dict(control))


if __name__ == "__main__":
    ThreadingHTTPServer.daemon_threads = True
    ThreadingHTTPServer(("0.0.0.0", 8080), Handler).serve_forever()
