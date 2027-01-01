# shellcheck shell=bash
# summary: pull session logs, or follow and save logcat

usage() {
  cat <<EOF
Usage: tools/logs.sh [--summary] [--watch] [--perf] [--crash] [--save] [--help]
  (no option)  pull the session logs into apps/vr/Logs/headset/ and print the newest file
  --summary    pull, then summarise the newest file
  --watch      follow Unity's lines in logcat (pulls nothing)
  --perf       follow the headset's VrApi performance lines (pulls nothing)
  --crash      save logcat's crash buffer into apps/vr/Logs/headset/
  --save       save the running app's logcat lines into apps/vr/Logs/headset/
  --help       show this
EOF
}

# save_logcat <name> <logcat args...>
save_logcat() {
  local out
  out="$LOG_DIR/$1-$(stamp).txt"
  shift
  mkdir -p "$LOG_DIR"
  device_adb logcat -d "$@" </dev/null >"$out"
  echo "$out"
}

pull_sessions() {
  local summary="$1" remote="/sdcard/Android/data/$APP_ID/files/logs" local_dir="Logs/headset"
  if ! device_adb shell "[ -d '$remote' ]" </dev/null; then
    die "No log folder on the headset ($remote). Start the app once so that it writes a session."
  fi

  cd "$VR_DIR"
  mkdir -p "$local_dir"
  device_adb pull "$remote/." "$local_dir/" >&2

  # The start time is in the name, so the last name in glob order is the newest.
  shopt -s nullglob
  local sessions=("$local_dir"/session-*.jsonl)
  [ "${#sessions[@]}" -gt 0 ] || die "The headset's log folder holds no session files."
  local newest="${sessions[-1]}"
  echo "$PWD/$newest"

  [ "$summary" -eq 0 ] || python3 -I tools/log_summary.py "$newest"
}

run() {
  local summary=0 follow="" crash=0 save=0 arg pid
  for arg in "$@"; do
    case "$arg" in
      --summary) summary=1 ;;
      --watch) follow=Unity ;;
      --perf) follow=VrApi ;;
      --crash) crash=1 ;;
      --save) save=1 ;;
      *) bad_option "$arg" ;;
    esac
  done
  require_device

  [ -z "$follow" ] || exec adb -s "$DEVICE" logcat -s "$follow"

  [ "$crash" -eq 0 ] || save_logcat crash -b crash
  if [ "$save" -eq 1 ]; then
    pid="$(device_adb shell pidof "$APP_ID" </dev/null | tr -d '\r')" || pid=""
    [ -n "$pid" ] || die "The app is not running, so there is no process to read. Start it, or try --crash."
    save_logcat logcat "--pid=${pid%% *}"
  fi
  if [ "$summary" -eq 1 ] || [ "$((crash + save))" -eq 0 ]; then
    pull_sessions "$summary"
  fi
}
