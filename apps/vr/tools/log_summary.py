#!/usr/bin/env python3
"""Prints a short plain-text summary of one headset session log (JSON lines)."""
import argparse
import json
import math
import os
import statistics
import sys
from collections import Counter
from datetime import datetime

SPEED_PERIOD_S = 5  # detector.speed is written this often
MARK_LINES = 8
REASONS = ("noboxnearaim", "overlaptoolow", "classchanged", "graceexpired", "cleared", "none")


def read(path):
    """The entries of the file and the number of lines that could not be read."""
    entries, bad = [], 0
    with open(path, "rb") as log:
        for raw in log:
            line = raw.decode("utf-8", errors="replace").strip()
            if not line:
                continue
            try:
                entry = json.loads(line)
            except (ValueError, RecursionError):
                entry = None
            if isinstance(entry, dict) and number(entry, "t") is not None:
                entries.append(entry)
            else:
                bad += 1
    return entries, bad


def number(mapping, key):
    value = mapping.get(key)
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        return None
    try:
        return value if math.isfinite(value) else None
    except OverflowError:
        return None


def fields(entry):
    value = entry.get("f")
    return value if isinstance(value, dict) else {}


def clean(value, limit=100):
    """One printable line of at most `limit` characters."""
    text = "".join(c if c.isprintable() else " " for c in str(value))
    return text if len(text) <= limit else text[: limit - 1] + "…"


def show(value, digits=1):
    return "?" if value is None else f"{value:.{digits}f}"


def mean(values):
    return statistics.fmean(values) if values else None


def p95(values):
    ordered = sorted(values)
    return ordered[math.ceil(0.95 * len(ordered)) - 1] if ordered else None


def named(entries, name):
    return [e for e in entries if e.get("e") == name]


def numbers(entries, key):
    return [v for v in (number(fields(e), key) for e in entries) if v is not None]


def header(path, entries, bad):
    started = next((fields(e) for e in named(entries, "app.started")), {})
    times = [e["t"] for e in entries]
    try:
        start = datetime.fromtimestamp(entries[0]["t"] / 1000).strftime("%Y-%m-%d %H:%M:%S")
    except (ValueError, OverflowError, OSError):
        start = "?"
    build = {True: "dev", False: "release"}.get(started.get("dev"), "?")
    seconds = int((max(times) - min(times)) / 1000)
    print(f"{os.path.basename(path)}")
    print(f"version {clean(started.get('version', '?'), 30)} ({build})  device {clean(started.get('device', '?'), 40)}"
          f"  model {clean(started.get('model', '?'), 40)}")
    skipped = f"  ({bad} unreadable lines skipped)" if bad else ""
    print(f"start {start}  duration {seconds // 60}m{seconds % 60:02d}s  {len(entries)} lines{skipped}")


def speed(entries):
    groups = {}
    for entry in named(entries, "detector.speed"):
        f = fields(entry)
        groups.setdefault((number(f, "layers"), number(f, "ms")), []).append(entry)
    print("\nSpeed by work limit")
    if not groups:
        print("  no detector.speed entries")
        return
    print("  layers    ms  results/s  frame ms  worst ms  long frames  seconds")
    for (layers, ms), group in groups.items():
        worst = numbers(group, "worstMs")
        print(f"  {show(layers, 0):>6}  {show(ms):>4}  {show(mean(numbers(group, 'perSecond'))):>9}"
              f"  {show(mean(numbers(group, 'frameMs'))):>8}  {show(max(worst, default=None)):>8}"
              f"  {sum(numbers(group, 'longFrames')):>11.0f}  {len(group) * SPEED_PERIOD_S:>7}")


def scan_seconds(entries):
    """Seconds spent in Scan mode, or the whole session when the mode events do not say."""
    first, last = entries[0]["t"], max(e["t"] for e in entries)
    total, since, seen = 0, None, False
    for entry in named(entries, "mode.changed"):
        f = fields(entry)
        if f.get("from") == "scan":
            total += entry["t"] - (first if since is None and not seen else entry["t"] if since is None else since)
            since, seen = None, True
        if f.get("to") == "scan":
            since, seen = entry["t"], True
    if since is not None:
        total += last - since
    return (total / 1000, "in Scan") if seen else ((last - first) / 1000, "of session")


def walk_locks(entries):
    """Lock changes worth counting, with how long each ended lock was held and label transitions."""
    acquired, held, switches, losses, transitions = 0, [], Counter(), Counter(), Counter()
    label_changes, label, since = 0, None, None
    for entry in named(entries, "scan.lock"):
        f = fields(entry)
        change, reason = f.get("change"), str(f.get("reason", "?"))
        new_label = f.get("label")
        if change == "acquired":
            acquired += 1
            label, since = new_label, entry["t"]
        elif change in ("switched", "lost"):
            # The app reports heldMs for a lost lock; for a switch it is 0, so time it from the log.
            ms = number(f, "heldMs")
            if not ms and since is not None:
                ms = entry["t"] - since
            if ms is not None:
                held.append(ms)
            if change == "lost":
                losses[reason] += 1
                label, since = None, None
                continue
            switches[reason] += 1
            differs = label is not None and new_label is not None and new_label != label
            if reason == "classchanged" or differs:
                label_changes += 1
            if differs:
                transitions[(clean(label, 30), clean(new_label, 30))] += 1
            label, since = new_label, entry["t"]
    return acquired, held, switches, losses, label_changes, transitions


def locks(entries):
    acquired, held, switches, losses, label_changes, transitions = walk_locks(entries)
    seconds, basis = scan_seconds(entries)

    def rate(count):
        return f"{count * 60 / seconds:.1f}/min" if seconds > 0 else "?/min"

    def by_reason(counts):
        order = [r for r in REASONS if r in counts] + sorted(set(counts) - set(REASONS))
        return ", ".join(f"{clean(r, 20)} {counts[r]} ({rate(counts[r])})" for r in order) or "none"

    print(f"\nLocks ({seconds:.0f} s {basis})")
    median = statistics.median(held) if held else None
    print(f"  acquired {acquired}  held ms: mean {show(mean(held), 0)}, median {show(median, 0)}")
    print(f"  switches {sum(switches.values())}: {by_reason(switches)}")
    print(f"  losses {sum(losses.values())}: {by_reason(losses)}")
    print(f"  label changes {label_changes} ({rate(label_changes)})")
    if transitions:
        top = "; ".join(f"{a} → {b} ×{n}" for (a, b), n in transitions.most_common(5))
        print(f"  top: {top}")


def jitter(entries):
    kept = [e for e in named(entries, "scan.lock") if fields(e).get("change") == "kept"]
    if not kept:
        return
    print(f"\nJitter ({len(kept)} kept entries)")
    for key in ("moved", "resized"):
        values = numbers(kept, key)
        print(f"  {key:<8} mean {show(mean(values), 4)}  p95 {show(p95(values), 4)}")
    print(f"  iou      mean {show(mean(numbers(kept, 'iou')), 3)}")


def scans(entries):
    phases = [fields(e) for e in named(entries, "scan.phase")]
    started = sum(f.get("to") == "scanning" for f in phases)
    cancelled = sum(f.get("from") == "scanning" and f.get("to") != "complete" for f in phases)
    saves = [fields(e).get("ok") for e in named(entries, "scan.saved")]
    failed = saves.count(False)
    print(f"\nScans: started {started}, completed {len(named(entries, 'scan.completed'))}, "
          f"cancelled {cancelled}, saved {saves.count(True)}" + (f", save failed {failed}" if failed else ""))


def mark_line(entry, start):
    f = fields(entry)
    name = entry.get("e")
    if name == "scan.lock":
        detail = (f"{f.get('change', '?')}/{f.get('reason', '?')} #{f.get('lockId', '?')} {f.get('label', '?')}"
                  f" iou {show(number(f, 'iou'), 2)} boxes {f.get('boxes', '?')}")
    elif name == "scan.phase":
        detail = f"{f.get('from', '?')} → {f.get('to', '?')} #{f.get('lockId', '?')}"
    else:
        name = f"{entry.get('l')} [{entry.get('a', '?')}]"
        detail = entry.get("m") or entry.get("e") or ""
    return f"    +{(entry['t'] - start) / 1000:.1f}s {clean(name, 30)} {clean(detail, 80)}"


def marks(entries, window):
    found = [(i, e) for i, e in enumerate(entries) if e.get("e") == "mark"]
    print(f"\nMarks: {len(found)}")
    start = entries[0]["t"]
    for index, mark in found:
        before = [e for e in entries[:index]
                  if 0 <= mark["t"] - e["t"] <= window * 1000
                  and (e.get("e") in ("scan.lock", "scan.phase") or e.get("l") in ("warn", "error"))]
        # Detailed kept/none entries arrive with every detector result; count them only.
        quiet = [e for e in before if e.get("e") == "scan.lock" and fields(e).get("change") in ("kept", "none")]
        loud = [e for e in before if e not in quiet]
        notes = [f"{len(quiet)} kept/none"] if quiet else []
        if len(loud) > MARK_LINES:
            notes.append(f"{len(loud) - MARK_LINES} earlier")
        extra = f"  (not shown: {', '.join(notes)})" if notes else ""
        nothing = "  nothing in the window" if not before else ""
        print(f"  mark {fields(mark).get('n', '?')} at +{(mark['t'] - start) / 1000:.1f}s{nothing}{extra}")
        for entry in loud[-MARK_LINES:]:
            print(mark_line(entry, start))


def problems(entries):
    print("\nWarnings and errors")
    found = [e for e in entries if e.get("l") in ("warn", "error")]
    if not found:
        print("  none")
        return
    areas = Counter((clean(e.get("a", "?"), 20), e["l"]) for e in found)
    print("  " + ", ".join(f"{area} {level} {n}" for (area, level), n in areas.most_common()))
    messages = dict.fromkeys(clean(e.get("m") or e.get("e") or "(no message)") for e in found)
    for message in list(messages)[:5]:
        print(f"  - {message}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("file")
    parser.add_argument("--marks-window", type=float, default=2, metavar="SECONDS",
                        help="how far before each mark to show events (default 2)")
    args = parser.parse_args()
    try:
        entries, bad = read(args.file)
    except OSError as error:
        parser.error(f"cannot read {args.file}: {error.strerror}")
    if not entries:
        skipped = f" ({bad} unreadable lines skipped)" if bad else ""
        print(f"{os.path.basename(args.file)}: no entries{skipped}")
        return
    header(args.file, entries, bad)
    speed(entries)
    locks(entries)
    jitter(entries)
    scans(entries)
    marks(entries, args.marks_window)
    problems(entries)


if __name__ == "__main__":
    main()
