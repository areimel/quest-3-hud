#!/usr/bin/env bash
# Builds the Quest APK in Unity batch mode.
# Usage: tools/build.sh [--dev]     (--dev makes a development build with debugging enabled)
set -uo pipefail
cd "$(dirname "$0")/.."
mkdir -p Builds Logs
log="Logs/build.log"

# AR Foundation parks its simulation settings in Assets/XR/Temp during a build. An interrupted build
# leaves the folder behind, which blocks the move in every later build. Unity recreates the settings.
parked="Assets/XR/Temp"
if [ -e "$parked" ]; then
  other=$(find "$parked" -mindepth 1 ! -name 'XRSimulationPreferences.asset' ! -name 'XRSimulationPreferences.asset.meta' \
    ! -name 'XRSimulationRuntimeSettings.asset' ! -name 'XRSimulationRuntimeSettings.asset.meta') || exit 1
  if [ -n "$other" ]; then
    echo "$parked holds files this script does not know. Move them, then build again:" >&2
    echo "$other" >&2
    exit 1
  fi
  echo "Removing $parked, left by an interrupted build."
  rm -r "$parked" && rm -f "$parked.meta" || exit 1
fi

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
