# shellcheck shell=bash
# summary: show the headset's view in a window on this PC
# shellcheck source=../lib/scrcpy.sh
. "$HEADSET_DIR/lib/scrcpy.sh"

usage() {
  cat <<EOF
Usage: tools/headset/headset.sh cast [--control] [--eye left|right|both] [--max-size <pixels>]
  --control                let the mouse and keyboard reach the headset (default view only)
$SCRCPY_USAGE
EOF
}

run() {
  local control=(--no-control)
  while [ $# -gt 0 ]; do
    if scrcpy_option "$@"; then
      shift "$SCRCPY_SHIFT"
    elif [ "$1" = --control ]; then
      control=()
      shift
    else
      bad_option "$1"
    fi
  done
  require_scrcpy
  require_device
  scrcpy_view_args
  exec scrcpy "${SCRCPY_ARGS[@]}" ${control[@]+"${control[@]}"}
}
