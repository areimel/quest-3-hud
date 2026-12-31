#!/usr/bin/env bash
# Builds the Quest APK in Unity batch mode.
# Usage: tools/build.sh [--dev]     (--dev makes a development build with debugging enabled)
set -uo pipefail
cd "$(dirname "$0")/.."
mkdir -p Builds Logs
log="Logs/build.log"
extra=()
[ "${1:-}" = "--dev" ] && extra=(--args "-hudDevelopment")
unity build . --target Android --execute-method Hud.Editor.BuildScript.BuildAndroid \
  --output Builds/quest3hud.apk --android-debug-key --allow-dirty-build --no-provenance \
  --log-file "$log" --no-tail --timeout 3600 "${extra[@]}"
code=$?
tools/clean_settings.sh
grep -E "error CS[0-9]+|\[HUD\] Build|BuildFailedException|Error building Player" "$log" | sort -u | head -40
[ $code -eq 0 ] && ls -lh Builds/quest3hud.apk
exit $code
