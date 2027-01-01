#!/usr/bin/env bash
# Controller for working with the headset over adb. Each command is one file in modules/.
# A module has a "# summary:" line and defines usage() and run().
set -euo pipefail
HEADSET_DIR="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
# shellcheck source=lib/common.sh
. "$HEADSET_DIR/lib/common.sh"

help_text() {
  cat <<EOF
Usage: tools/headset/headset.sh [--serial <id>] <command> [args]
  --serial <id>  which headset to use (or set HEADSET_SERIAL)
  --help         show this; "<command> --help" shows a command's options

Commands:
EOF
  local module
  for module in "$HEADSET_DIR"/modules/*.sh; do
    printf '  %-9s %s\n' "$(basename "$module" .sh)" "$(sed -n 's/^# summary: //p' "$module" | head -n 1)"
  done
}

SERIAL="${HEADSET_SERIAL:-}"
args=()
while [ $# -gt 0 ]; do
  case "$1" in
    --serial)
      [ $# -ge 2 ] || die "--serial needs an id." 2
      SERIAL="$2"
      shift 2
      ;;
    --serial=*) SERIAL="${1#--serial=}"; shift ;;
    *) args+=("$1"); shift ;;
  esac
done
set -- ${args[@]+"${args[@]}"}

if [ $# -eq 0 ]; then
  help_text >&2
  exit 2
fi
command="$1"
shift
case "$command" in
  --help | -h | help) help_text; exit 0 ;;
esac

module="$HEADSET_DIR/modules/$command.sh"
if [[ ! "$command" =~ ^[a-z][a-z0-9_-]*$ ]] || [ ! -f "$module" ]; then
  say "Unknown command: $command"
  help_text >&2
  exit 2
fi
# shellcheck source=/dev/null
. "$module"

for arg in "$@"; do
  case "$arg" in
    --help | -h) usage; exit 0 ;;
  esac
done
run "$@"
