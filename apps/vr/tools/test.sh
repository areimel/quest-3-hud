#!/usr/bin/env bash
# Runs the tests in Unity batch mode and prints a summary.
# Usage: tools/test.sh [EditMode|PlayMode] [name filter]
set -uo pipefail
cd "$(dirname "$0")/.."
mode="${1:-EditMode}"
filter="${2:-}"
mkdir -p Logs
out="Logs/tests-$mode.xml"
log="Logs/tests-$mode.log"
rm -f "$out"
args=(test . --mode "$mode" --output "$out" --timeout 1800)
[ -n "$filter" ] && args+=(--filter "$filter")
unity "${args[@]}" -- -buildTarget Android > "$log" 2>&1
code=$?
tools/clean_settings.sh
grep -E "error CS[0-9]+" "$log" | sort -u | head -40
python3 tools/test_summary.py "$out" || code=1
exit $code
