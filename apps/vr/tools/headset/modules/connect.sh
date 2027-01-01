# shellcheck shell=bash
# summary: connect over Wi-Fi: reconnect, setup, status, off

usage() {
  cat <<EOF
Usage: tools/headset/headset.sh connect [setup|status|off]
  (no option)  reconnect over Wi-Fi
  setup        with the USB cable in, open adb over Wi-Fi and remember the address
  status       connection, address, model, OS, battery, worn or asleep
  off          go back to USB only and forget the address
EOF
}

setup() {
  local ip address serialno try
  # After "off", the headset takes about three seconds to come back on USB.
  for try in 1 2 3 4; do
    ! select_device usb || break
    sleep 1
  done
  require_device usb
  serialno="$(device_prop ro.serialno)"
  ip="$(wlan_ip)"
  [ -n "$ip" ] || die "The headset is not on Wi-Fi. Join the same network as this PC and try again."
  address="$ip:$ADB_PORT"
  device_adb tcpip "$ADB_PORT" >&2
  for try in 1 2 3 4 5 6 7 8 9 10; do
    if wifi_connect "$address"; then
      if [ "$(serial_of "$address")" != "$serialno" ]; then
        adb disconnect "$address" >/dev/null 2>&1 || true
        die "Another device answered at $address, so it was disconnected. Check the network and try again."
      fi
      remember_headset "$address" "$serialno"
      say "Connected over Wi-Fi. The cable can come out."
      echo "$address"
      return 0
    fi
    [ "$try" -eq 10 ] || sleep 1
  done
  die "Could not connect to $address. Check that this PC and the headset are on the same network."
}

on_wifi() { select_device && [ "$DEVICE_KIND" = wifi ]; }

reconnect() {
  if on_wifi; then
    say "Already connected over Wi-Fi."
  elif ! { reconnect_wifi && on_wifi; }; then
    [ -z "$DEVICE" ] || die "The headset is on USB only. Run: tools/headset/headset.sh connect setup"
    explain_missing
  fi
  echo "$DEVICE"
}

status() {
  local address battery wake worn
  require_device
  if [ "$DEVICE_KIND" = wifi ]; then
    address="$DEVICE"
  else
    address="$(wlan_ip)"
  fi
  battery="$(device_adb shell dumpsys battery </dev/null | tr -d '\r' | awk '$1 == "level:" { print $2 }')" || battery=""
  wake="$(device_adb shell dumpsys power </dev/null | tr -d '\r' | sed -n 's/^ *mWakefulness=//p' | awk 'NR == 1')" || wake=""
  worn="$(device_adb shell dumpsys vrpowermanager </dev/null 2>/dev/null | tr -d '\r' | sed -n 's/^ *State: *//p')" || worn=""
  cat <<EOF
Connection: $DEVICE_KIND
Address:    ${address:-unknown}
Model:      $(device_prop ro.product.model)
OS:         Android $(device_prop ro.build.version.release), build $(device_prop ro.build.version.incremental)
Battery:    ${battery:-unknown}%
Power:      ${wake:-unknown}
Worn:       ${worn:-unknown}
EOF
}

off() {
  local address ip out
  require_device
  if [ "$DEVICE_KIND" = wifi ]; then
    address="$DEVICE"
  else
    ip="$(wlan_ip)"
    address="${ip:+$ip:$ADB_PORT}"
    address="${address:-$(remembered_address)}"
  fi
  device_adb usb >&2 || die "The headset did not accept the switch back to USB. Nothing changed."
  forget_address
  if [ -z "$address" ]; then
    say "Switched to USB. There was no Wi-Fi address to check."
    return 0
  fi
  adb disconnect "$address" >/dev/null 2>&1 || true
  sleep 2
  out="$(timeout 5 adb connect "$address" </dev/null 2>&1)" || true
  adb disconnect "$address" >/dev/null 2>&1 || true
  if grep -qE '^(already )?connected to ' <<<"$out"; then
    die "The port is still open: $address accepts connections. Restart the headset to close it."
  elif grep -qi 'refused' <<<"$out"; then
    say "Wi-Fi adb is off: $address refuses connections. The address is forgotten."
  else
    say "Switched to USB and forgot the address, but could not confirm that the port on $address is closed."
  fi
}

run() {
  [ $# -le 1 ] || bad_option "$2"
  case "${1:-}" in
    "") reconnect ;;
    setup) setup ;;
    status) status ;;
    off) off ;;
    *) bad_option "$1" ;;
  esac
}
