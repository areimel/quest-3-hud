#!/usr/bin/env bash
# Pulls the session logs from the connected headset into Logs/headset/, or follows logcat.
set -euo pipefail
cd "$(dirname "$0")/.."
package="com.areimel.quest3hud"
remote="/sdcard/Android/data/$package/files/logs"
local_dir="Logs/headset"

usage() {
  cat <<EOF
Usage: tools/logs.sh [--summary] [--watch] [--help]
  (no option)  pull the session logs into apps/vr/$local_dir/ and print the newest file
  --summary    pull, then summarise the newest file
  --watch      follow Unity's lines in logcat (pulls nothing)
  --help       show this
EOF
}

summary=0
watch=0
for arg in "$@"; do
  case "$arg" in
    --summary) summary=1 ;;
    --watch) watch=1 ;;
    --help | -h) usage; exit 0 ;;
    *) echo "Unknown option: $arg" >&2; usage >&2; exit 2 ;;
  esac
done

if ! adb get-state >/dev/null 2>&1; then
  echo "No headset found. Connect it by USB (one device only), enable developer mode, and accept the USB debugging prompt inside the headset." >&2
  exit 1
fi

[ "$watch" -eq 0 ] || exec adb logcat -s Unity

if ! adb shell "[ -d '$remote' ]" </dev/null; then
  echo "No log folder on the headset ($remote). Start the app once so that it writes a session." >&2
  exit 1
fi

mkdir -p "$local_dir"
adb pull "$remote/." "$local_dir/" >&2

# The start time is in the name, so the last name in glob order is the newest.
shopt -s nullglob
sessions=("$local_dir"/session-*.jsonl)
if [ "${#sessions[@]}" -eq 0 ]; then
  echo "The headset's log folder holds no session files." >&2
  exit 1
fi
newest="${sessions[-1]}"
echo "$PWD/$newest"

[ "$summary" -eq 0 ] || python3 -I tools/log_summary.py "$newest"
