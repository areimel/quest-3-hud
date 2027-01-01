# shellcheck shell=bash
# summary: take screenshots, record video, pull headset recordings
# shellcheck source=../lib/scrcpy.sh
. "$HEADSET_DIR/lib/scrcpy.sh"

SHOTS_DIR="/sdcard/Oculus/Screenshots"
VIDEOS_DIR="/sdcard/Oculus/VideoShots"

usage() {
  cat <<EOF
Usage: tools/headset/headset.sh capture [screenshot|record|pull]
  screenshot [--both-eyes]  take a screenshot into apps/vr/Logs/ (the default)
  record [seconds]          record the view, without sound, into apps/vr/Logs/ (default 15)
  pull [--all]              copy the newest (or every) recording started in the headset
Options for record:
$SCRCPY_USAGE
EOF
}

# Names in a folder on the headset, newest first. Only plain names, because they go into
# commands on the headset and paths on this PC.
remote_files() {
  device_adb shell "ls -1t '$1' 2>/dev/null || true" </dev/null | tr -d '\r' |
    { grep -E '^[A-Za-z0-9_][A-Za-z0-9._-]*$' || true; }
}

remote_size() { device_adb shell "stat -c %s '$1' 2>/dev/null || true" </dev/null | tr -d '\r'; }

screenshot() {
  local both=0 arg out before name="" size="" last="" try
  for arg in "$@"; do
    case "$arg" in
      --both-eyes) both=1 ;;
      *) bad_option "$arg" ;;
    esac
  done
  require_device
  mkdir -p "$VR_DIR/Logs"

  if [ "$both" -eq 1 ]; then
    out="$VR_DIR/Logs/headset-$(stamp).png"
    if ! device_adb exec-out screencap -p </dev/null >"$out" || [ ! -s "$out" ]; then
      rm -f "$out"
      die "The screenshot failed."
    fi
    echo "$out"
    return 0
  fi

  before="$(remote_files "$SHOTS_DIR")"
  device_adb shell am startservice -n com.oculus.metacam/.capture.CaptureService -a TAKE_SCREENSHOT </dev/null >&2
  for try in $(seq 1 15); do
    [ -n "$name" ] || name="$(remote_files "$SHOTS_DIR" | grep -vxF -- "$before" | head -n 1)" || true
    if [ -n "$name" ]; then
      size="$(remote_size "$SHOTS_DIR/$name")"
      # Done once two looks in a row give the same size.
      [ "${size:-0}" -gt 0 ] && [ "$size" = "$last" ] && break
      last="$size"
      size=""
    fi
    sleep 1
  done
  [ -n "$size" ] || die "No screenshot appeared. Put the headset on or wake it, then try again."
  out="$VR_DIR/Logs/headset-$(stamp).jpg"
  device_adb pull "$SHOTS_DIR/$name" "$out" </dev/null >&2
  echo "$out"
}

record() {
  local seconds="" out
  while [ $# -gt 0 ]; do
    if scrcpy_option "$@"; then
      shift "$SCRCPY_SHIFT"
    elif [[ -z "$seconds" && "$1" =~ ^[1-9][0-9]*$ ]]; then
      seconds="$1"
      shift
    else
      bad_option "$1"
    fi
  done
  require_scrcpy
  require_device
  scrcpy_view_args
  mkdir -p "$VR_DIR/Logs"
  out="$VR_DIR/Logs/headset-$(stamp).mp4"
  scrcpy "${SCRCPY_ARGS[@]}" --no-window --no-control "--time-limit=${seconds:-15}" "--record=$out" </dev/null >&2
  [ -s "$out" ] || die "scrcpy recorded nothing. Put the headset on or wake it, then try again."
  echo "$out"
}

pull_videos() {
  local all=0 arg names name
  for arg in "$@"; do
    case "$arg" in
      --all) all=1 ;;
      *) bad_option "$arg" ;;
    esac
  done
  require_device
  names="$(remote_files "$VIDEOS_DIR" | grep -i '\.mp4$')" ||
    die "No recordings in $VIDEOS_DIR. Start one from the headset's camera menu."
  [ "$all" -eq 1 ] || names="${names%%$'\n'*}"
  mkdir -p "$LOG_DIR"
  while IFS= read -r name; do
    device_adb pull "$VIDEOS_DIR/$name" "$LOG_DIR/$name" </dev/null >&2
    echo "$LOG_DIR/$name"
  done <<<"$names"
}

run() {
  local action="screenshot"
  case "${1:-}" in
    screenshot | record | pull)
      action="$1"
      shift
      ;;
  esac
  case "$action" in
    screenshot) screenshot "$@" ;;
    record) record "$@" ;;
    pull) pull_videos "$@" ;;
  esac
}
