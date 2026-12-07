#!/usr/bin/env python3
"""Export a device's event history to CSV (C3 power lab measurements, docs/c3-power-lab.md).

Usage:
  HOMEAPPS_TOKEN=<access token of a household member> \
    python3 scripts/devices-export-events.py https://app.localhost <deviceId> [--since 2026-12-07T00:00:00Z] [--insecure] > cycles.csv

One row per event, oldest first: occurredAt, name, then every field of the event's data as its own column
(for `cycle`: n, mode, interval_s, ready_ms, prev_cycle_ms, failed_before, rssi). A summary goes to stderr:
count, gaps longer than 2.5 intervals, median and p95 of prev_cycle_ms. Standard library only.
"""
import argparse
import csv
import json
import os
import ssl
import statistics
import sys
import urllib.request
from datetime import datetime


def fetch(base, device, token, insecure):
    ctx = ssl._create_unverified_context() if insecure else None
    skip, out = 0, []
    while True:
        req = urllib.request.Request(f"{base.rstrip('/')}/devices/{device}/events?skip={skip}&limit=200",
                                     headers={"Authorization": f"Bearer {token}"})
        with urllib.request.urlopen(req, context=ctx, timeout=30) as r:
            page = json.load(r)
        out.extend(page)
        if len(page) < 200:
            return out
        skip += 200


def at(e):
    return datetime.fromisoformat(e["occurredAt"].replace("Z", "+00:00"))


def main():
    p = argparse.ArgumentParser()
    p.add_argument("base")
    p.add_argument("device")
    p.add_argument("--since")
    p.add_argument("--insecure", action="store_true", help="local dev with a self-signed certificate")
    a = p.parse_args()
    token = os.environ.get("HOMEAPPS_TOKEN")
    if not token:
        sys.exit("Set HOMEAPPS_TOKEN to a member's access token.")

    events = sorted(fetch(a.base, a.device, token, a.insecure), key=at)
    if a.since:
        since = datetime.fromisoformat(a.since.replace("Z", "+00:00"))
        events = [e for e in events if at(e) >= since]

    rows, keys = [], []
    for e in events:
        data = e.get("data") or {}
        if isinstance(data, str):
            data = json.loads(data)
        for k in data:
            if k not in keys:
                keys.append(k)
        rows.append({"occurredAt": e["occurredAt"], "name": e["name"], **data})
    w = csv.DictWriter(sys.stdout, fieldnames=["occurredAt", "name", *keys])
    w.writeheader()
    w.writerows(rows)

    cycles = [r for r, e in zip(rows, events) if e["name"] == "cycle"]
    times = [at(e) for e in events if e["name"] == "cycle"]
    gaps = [(b - a_).total_seconds() for a_, b in zip(times, times[1:])]
    long_gaps = [g for g, c in zip(gaps, cycles[1:]) if g > 2.5 * float(c.get("interval_s") or 60)]
    durations = sorted(int(c["prev_cycle_ms"]) for c in cycles if int(c.get("prev_cycle_ms", -1)) >= 0)
    print(f"events={len(events)} cycles={len(cycles)} boots={sum(e['name'] == 'boot' for e in events)} "
          f"gaps>2.5x={len(long_gaps)} longest_gap_s={max(gaps, default=0):.0f}", file=sys.stderr)
    if durations:
        p95 = durations[min(len(durations) - 1, int(len(durations) * 0.95))]
        print(f"cycle_ms median={statistics.median(durations):.0f} p95={p95}", file=sys.stderr)


if __name__ == "__main__":
    main()
