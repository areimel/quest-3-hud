# shellcheck shell=bash
# Shared by the controller and every module: names, paths, messages and device finding.
# Reads HEADSET_DIR and SERIAL; require_device sets DEVICE and DEVICE_KIND.

APP_ID="com.areimel.quest3hud"
VR_DIR="$(cd "$HEADSET_DIR/../.." && pwd)"
LOG_DIR="$VR_DIR/Logs/headset"
ADDRESS_FILE="$HEADSET_DIR/.address"
ADB_PORT=5555
DEVICE=""
DEVICE_KIND=""
SILENT=""

say() { printf '%s\n' "$*" >&2; }

# die <message> [exit code]
die() {
  say "$1"
  exit "${2:-1}"
}

# For a module's unknown or surplus argument.
bad_option() {
  say "Unknown option: $1"
  usage >&2
  exit 2
}

stamp() { date +%Y%m%d-%H%M%S; }

# adb aimed at the chosen headset.
device_adb() { adb -s "$DEVICE" "$@"; }

device_prop() { device_adb shell getprop "$1" </dev/null | tr -d '\r'; }

device_list() { adb devices -l </dev/null | tr -d '\r'; }

# Ids of the Quest headsets that are ready. A phone may be attached too.
quest_ids() { device_list | awk '$2 == "device" && / model:Quest_/ { print $1 }'; }

# Ids in a given state. adb often gives no model for these, so keep the unnamed ones.
ids_in_state() {
  device_list | awk -v state="$1" '$2 == state && (!/ model:/ || / model:Quest_/) { print $1 }'
}

kind_of() {
  case "$1" in
    *:* | *_adb*) echo wifi ;;
    *) echo usb ;;
  esac
}

# The headset's IPv4 address on Wi-Fi, or nothing.
wlan_ip() {
  device_adb shell ip -4 -o addr show wlan0 </dev/null 2>/dev/null |
    awk '{ for (i = 1; i < NF; i++) if ($i == "inet") { sub("/.*", "", $(i + 1)); print $(i + 1); exit } }' || true
}

remember_address() { printf '%s\n' "$1" >"$ADDRESS_FILE"; }
remembered_address() { [ ! -f "$ADDRESS_FILE" ] || head -n 1 "$ADDRESS_FILE"; }
forget_address() { rm -f "$ADDRESS_FILE"; }

mdns_addresses() {
  adb mdns services </dev/null 2>/dev/null | tr -d '\r' | awk '$2 ~ /^_adb\._tcp/ { print $3 }' || true
}

# adb connect can exit 0 when it fails, so its text decides.
adb_connect() {
  local out
  out="$(timeout 5 adb connect "$1" </dev/null 2>&1)" || return 1
  grep -qE '^(already )?connected to ' <<<"$out"
}

# Connects to an address and succeeds only if a ready Quest answers there.
wifi_connect() {
  local address="$1" try
  if ids_in_state offline | grep -qxF -- "$address"; then
    adb disconnect "$address" >/dev/null 2>&1 || true
  fi
  adb_connect "$address" || return 1
  for try in 1 2 3; do
    if quest_ids | grep -qxF -- "$address"; then
      return 0
    fi
    # Something else on the network answered: let it go.
    if device_list | awk -v id="$address" '$1 == id && $2 == "device" { found = 1 } END { exit !found }'; then
      adb disconnect "$address" >/dev/null 2>&1 || true
      return 1
    fi
    [ "$try" -eq 3 ] || sleep 1
  done
  return 1
}

# Tries what mDNS announces, then the remembered address.
reconnect_wifi() {
  local address
  for address in $(mdns_addresses) $(remembered_address); do
    if wifi_connect "$address"; then
      remember_address "$address"
      say "Connected over Wi-Fi to $address."
      return 0
    fi
  done
  return 1
}

# select_device [usb]: sets DEVICE from the ready headsets. Fails if there is none.
# A sleeping headset turns its Wi-Fi off after about two minutes, but adb goes on listing it
# as ready and would wait for it for ever. Those end up in SILENT.
select_device() {
  local only="${1:-}" id serialno
  local -A chosen=()
  SILENT=""
  for id in $(quest_ids); do
    [ -z "$only" ] || [ "$(kind_of "$id")" = "$only" ] || continue
    if ! serialno="$(timeout 5 adb -s "$id" shell getprop ro.serialno </dev/null 2>/dev/null | tr -d '\r')"; then
      SILENT="$id"
      continue
    fi
    serialno="${serialno:-$id}"
    [ -z "$SERIAL" ] || [ "$SERIAL" = "$id" ] || [ "$SERIAL" = "$serialno" ] || continue
    # The same headset twice: Wi-Fi wins.
    if [ -z "${chosen[$serialno]:-}" ] || [ "$(kind_of "$id")" = wifi ]; then
      chosen[$serialno]="$id"
    fi
  done
  [ "${#chosen[@]}" -gt 0 ] || return 1
  if [ "${#chosen[@]}" -gt 1 ]; then
    say "More than one headset is connected. Choose one with --serial <id>:"
    for serialno in "${!chosen[@]}"; do
      say "  $serialno  (${chosen[$serialno]})"
    done
    exit 1
  fi
  for id in "${chosen[@]}"; do DEVICE="$id"; done
  DEVICE_KIND="$(kind_of "$DEVICE")"
}

explain_missing() {
  local ids
  if [ -n "$SILENT" ]; then
    die "The headset at $SILENT is not answering. It is probably asleep: put it on or press its power button, then try again."
  fi
  ids="$(ids_in_state unauthorized | paste -sd ' ')"
  if [ -n "$ids" ]; then
    die "A device is unauthorized ($ids). If it is the headset, put it on and accept the USB debugging prompt."
  fi
  ids="$(ids_in_state offline | paste -sd ' ')"
  if [ -n "$ids" ]; then
    die "A device is offline ($ids). Wake the headset, or unplug it and plug it in again."
  fi
  [ -z "$SERIAL" ] || die "No ready headset matches --serial $SERIAL. See: adb devices -l"
  if [ "${1:-}" = usb ]; then
    die "No headset on USB. Plug it in, enable developer mode and accept the USB debugging prompt inside the headset."
  fi
  die "No headset found. Plug it in by USB and run: tools/headset/headset.sh connect setup"
}

# require_device [usb]: picks the headset, reconnecting over Wi-Fi if needed, or stops.
require_device() {
  command -v adb >/dev/null || die "adb is not installed or not on PATH."
  ! select_device "${1:-}" || return 0
  if [ "${1:-}" != usb ]; then
    # Drop a dead connection, so that the next attempt is a real one.
    [[ "$SILENT" != *:* ]] || adb disconnect "$SILENT" >/dev/null 2>&1 || true
    local silent="$SILENT"
    if [[ "$SERIAL" == *:* ]]; then
      wifi_connect "$SERIAL" || true
    else
      reconnect_wifi || true
    fi
    ! select_device || return 0
    SILENT="${SILENT:-$silent}"
  fi
  explain_missing "${1:-}"
}
