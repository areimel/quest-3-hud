# shellcheck shell=bash
# The scrcpy check and the view arguments, for capture and cast.

SCRCPY_EYE=left
SCRCPY_MAX_SIZE=1200
SCRCPY_USAGE="  --eye left|right|both    which eye to show (default left; HEADSET_CROP and HEADSET_ANGLE override)
  --max-size <pixels>      longest side of the picture (default $SCRCPY_MAX_SIZE)"

require_scrcpy() {
  local version
  command -v scrcpy >/dev/null || die "scrcpy is not installed. Version 4.0 or newer is needed."
  version="$(scrcpy --version 2>/dev/null | awk 'NR == 1 { print $2 }')" || version=""
  [[ "${version%%.*}" =~ ^[0-9]+$ ]] && [ "${version%%.*}" -ge 4 ] ||
    die "scrcpy ${version:-(unknown version)} is too old. Version 4.0 or newer is needed."
}

# scrcpy_option <args...>: takes a shared option off the front and sets SCRCPY_SHIFT.
scrcpy_option() {
  case "$1" in
    --eye)
      case "${2:-}" in
        left | right | both) SCRCPY_EYE="$2" ;;
        *) die "--eye takes left, right or both." 2 ;;
      esac
      ;;
    --max-size)
      [[ "${2:-}" =~ ^[0-9]+$ ]] || die "--max-size takes a number." 2
      SCRCPY_MAX_SIZE="$2"
      ;;
    *) return 1 ;;
  esac
  SCRCPY_SHIFT=2
}

# Fills SCRCPY_ARGS. The eye values are for a 4128x2208 frame and vary by OS version.
scrcpy_view_args() {
  local crop angle
  SCRCPY_ARGS=(-s "$DEVICE" --no-audio "--max-size=$SCRCPY_MAX_SIZE")
  case "$SCRCPY_EYE" in
    left) crop="2064:2208:0:0" angle=21 ;;
    right) crop="2064:2208:2064:0" angle=-21 ;;
    both) return 0 ;;
  esac
  SCRCPY_ARGS+=("--crop=${HEADSET_CROP:-$crop}" "--angle=${HEADSET_ANGLE:-$angle}")
}
