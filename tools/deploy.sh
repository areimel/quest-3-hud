#!/usr/bin/env bash
# Installs the built APK on the connected headset and launches it.
set -euo pipefail
cd "$(dirname "$0")/.."
apk="Builds/quest3hud.apk"
package="com.areimel.quest3hud"
[ -f "$apk" ] || { echo "No APK at $apk. Run tools/build.sh first."; exit 1; }
if ! adb get-state >/dev/null 2>&1; then
  echo "No headset found. Connect it by USB, enable developer mode, and accept the USB debugging prompt inside the headset."
  exit 1
fi
adb install -r "$apk"
adb shell monkey -p "$package" -c android.intent.category.LAUNCHER 1 >/dev/null
echo "Launched $package. Follow logs with: adb logcat -s Unity"
