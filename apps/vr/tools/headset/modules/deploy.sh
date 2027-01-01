# shellcheck shell=bash
# summary: install the APK on the headset and launch it

usage() {
  cat <<EOF
Usage: tools/deploy.sh [apk] [--no-launch]
  apk          the APK to install (default apps/vr/Builds/quest3hud.apk)
  --no-launch  install only
EOF
}

run() {
  local apk="" launch=1 arg out code=0
  for arg in "$@"; do
    case "$arg" in
      --no-launch) launch=0 ;;
      -*) bad_option "$arg" ;;
      *)
        [ -z "$apk" ] || bad_option "$arg"
        apk="$arg"
        ;;
    esac
  done
  apk="${apk:-$VR_DIR/Builds/quest3hud.apk}"
  [ -f "$apk" ] || die "No APK at $apk. Run tools/build.sh first."
  require_device

  out="$(device_adb install -r "$apk" </dev/null 2>&1)" || code=$?
  say "$out"
  if grep -q INSTALL_FAILED_UPDATE_INCOMPATIBLE <<<"$out"; then
    say "This APK was signed with a different debug key (another PC's) than the installed app, so it cannot update it."
    die "Uninstalling the app would allow the install, but erases its saved data. Nothing was uninstalled."
  fi
  { [ "$code" -eq 0 ] && ! grep -q '^Failure' <<<"$out"; } || die "The install failed."

  [ "$launch" -eq 1 ] || return 0
  out="$(device_adb shell am start -n "$APP_ID/com.unity3d.player.UnityPlayerGameActivity" </dev/null 2>&1)" || die "$out"
  ! grep -q '^Error' <<<"$out" || die "$out"
  say "Launched $APP_ID. Follow logs with: tools/logs.sh --watch"
}
