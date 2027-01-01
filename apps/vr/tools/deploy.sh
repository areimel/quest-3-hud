#!/usr/bin/env bash
# Installs the built APK on the connected headset and launches it.
# --align starts it with the controller alignment view (development builds only).
set -euo pipefail
cd "$(dirname "$0")/.."
apk="Builds/quest3hud.apk"
package="com.areimel.quest3hud"
align=false
for arg in "$@"; do
  case "$arg" in
    --align) align=true ;;
    *) echo "Unknown option: $arg. Usage: tools/deploy.sh [--align]" >&2; exit 2 ;;
  esac
done
[ -f "$apk" ] || { echo "No APK at $apk. Run tools/build.sh first."; exit 1; }
if ! adb get-state >/dev/null 2>&1; then
  echo "No headset found. Connect it by USB, enable developer mode, and accept the USB debugging prompt inside the headset."
  exit 1
fi
adb install -r "$apk"
if $align; then
  activity=$(adb shell cmd package resolve-activity --brief -a android.intent.action.MAIN \
    -c android.intent.category.LAUNCHER "$package" | tail -n 1 | tr -d '\r')
  [[ "$activity" == "$package/"* ]] || { echo "Could not find the launch activity of $package." >&2; exit 1; }
  # A running app would keep its old intent, without the extra.
  adb shell am force-stop "$package"
  adb shell am start -a android.intent.action.MAIN -c android.intent.category.LAUNCHER \
    -n "$activity" --ez alignment true >/dev/null
  echo "Launched $package with the alignment view (needs a build made with tools/build.sh --dev)."
else
  adb shell monkey -p "$package" -c android.intent.category.LAUNCHER 1 >/dev/null
  echo "Launched $package."
fi
echo "Follow logs with: adb logcat -s Unity"
