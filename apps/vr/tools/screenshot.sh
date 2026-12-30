#!/usr/bin/env bash
# Saves a screenshot from the connected headset into Logs/.
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p Logs
out="Logs/headset-$(date +%Y%m%d-%H%M%S).png"
adb exec-out screencap -p > "$out"
echo "$out"
