#!/usr/bin/env bash
# Tests the headset scripts against fake adb and scrcpy, on a copy of tools/. No device is touched.
set -uo pipefail
tools="$(cd "$(dirname "$0")/../.." && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/vr/Builds" "$tmp/bin" "$tmp/fake"
cp -r "$tools" "$tmp/vr/tools"
export FAKE="$tmp/fake"

cat >"$tmp/bin/adb" <<'FAKE_ADB'
#!/usr/bin/env bash
echo "$*" >>"$FAKE/calls"
id=""
[ "$1" != -s ] || { id="$2"; shift 2; }
case "$*" in
  "devices -l") echo "List of devices attached"; cat "$FAKE/devices" ;;
  "mdns services") echo "List of discovered mdns services"; cat "$FAKE/mdns" ;;
  connect\ *)
    if grep -qxF "$2" "$FAKE/reachable"; then
      echo "$2 device product:eureka model:Quest_3" >>"$FAKE/devices"
      echo "connected to $2"
    else echo "failed to connect to '$2': Connection refused"; fi ;;
  disconnect\ *) grep -vF "$2 " "$FAKE/devices" >"$FAKE/left"; mv "$FAKE/left" "$FAKE/devices" ;;
  "shell getprop ro.serialno")
    [ ! -f "$FAKE/asleep" ] || exec sleep 20
    cat "$FAKE/serial-$id" 2>/dev/null || echo SERIAL1 ;;
  "shell ip -4 -o addr show wlan0") echo "3: wlan0    inet 192.168.1.50/24 brd 192.168.1.255" ;;
  "shell dumpsys battery") echo "  level: 85" ;;
  "shell dumpsys power") echo "  mWakefulness=Asleep" ;;
  install\ *) cat "$FAKE/install" ;;
  "shell pidof"*) echo 4321 ;;
  "shell ls -1t"*Screenshots*) cat "$FAKE/shots" 2>/dev/null ;;
  "shell ls -1t"*VideoShots*) printf '%s\n' "../bad.mp4" "a'b.mp4" new.mp4 old.mp4 ;;
  "shell am startservice"*) echo new.jpg >"$FAKE/shots" ;;
  "shell stat"*) echo 100 ;;
  pull\ *session*|pull\ */logs/.*) echo x >"$3/session-20270101.jsonl" ;;
  pull\ *) echo x >"$3" ;;
  exec-out\ *) echo png ;;
esac
exit 0
FAKE_ADB
cat >"$tmp/bin/scrcpy" <<'FAKE_SCRCPY'
#!/usr/bin/env bash
[ "$1" != --version ] || { echo "scrcpy ${FAKE_SCRCPY_VERSION:-4.0} <url>"; exit 0; }
echo "scrcpy $*" >>"$FAKE/calls"
for a in "$@"; do [[ "$a" != --record=* ]] || echo x >"${a#--record=}"; done
FAKE_SCRCPY
chmod +x "$tmp/bin/adb" "$tmp/bin/scrcpy"
export PATH="$tmp/bin:$PATH"
unset HEADSET_SERIAL HEADSET_CROP HEADSET_ANGLE
[ "$(command -v adb)" = "$tmp/bin/adb" ] && [ "$(command -v scrcpy)" = "$tmp/bin/scrcpy" ] ||
  { echo "The fakes are not first on PATH; stopping."; exit 1; }

vr="$tmp/vr"
headset="$vr/tools/headset/headset.sh"
export XDG_CONFIG_HOME="$tmp/config"
address="$XDG_CONFIG_HOME/quest3hud/headset"
ip=192.168.1.50:5555
usb="SERIAL1 device usb:1-2 product:eureka model:Quest_3"
wifi="$ip device product:eureka model:Quest_3"
phone="PHONE1 device usb:1-3 product:x model:Pixel_8"
failed=0

reset() { # device lines
  rm -rf "$FAKE"; mkdir -p "$FAKE"; rm -f "$address"; mkdir -p "$(dirname "$address")"
  : >"$FAKE/devices"; : >"$FAKE/mdns"; : >"$FAKE/reachable"; : >"$FAKE/calls"
  echo Success >"$FAKE/install"
  [ $# -eq 0 ] || printf '%s\n' "$@" >"$FAKE/devices"
}
check() { # name, wanted exit code, text expected in output, command...
  local name="$1" want="$2" text="$3" out code
  shift 3
  out="$("$@" 2>&1)"; code=$?
  if [ "$code" -eq "$want" ] && grep -qF -- "$text" <<<"$out"; then echo "ok   $name"
  else echo "FAIL $name (exit $code, wanted $want '$text')"; sed 's/^/     /' <<<"$out"; failed=1; fi
}
called() { check "$1" 0 "" grep -qF -- "$2" "$FAKE/calls"; }
not_called() { check "$1" 1 "" grep -qF -- "$2" "$FAKE/calls"; }
touch "$vr/Builds/quest3hud.apk"

# A sleeping headset stays in adb's list but never answers.
reset "$wifi"; touch "$FAKE/asleep"
check "asleep" 1 "is not answering. It is probably asleep" "$headset" deploy
not_called "nothing installed on a sleeping headset" "install"

reset
check "no device" 1 "connect setup" "$headset" deploy
reset "$phone"
check "phone only is ignored" 1 "No headset found" "$headset" deploy
not_called "nothing installed on the phone" "install"
reset "$usb" "$phone"
check "USB only" 0 "Launched" "$headset" deploy
called "installs over USB" "-s SERIAL1 install -r"
reset "$usb" "$wifi"
check "USB and Wi-Fi, same headset" 0 "Launched" "$headset" deploy
called "prefers Wi-Fi" "-s $ip install -r"
reset "$usb" "SERIAL2 device usb:1-4 model:Quest_3S"
echo SERIAL2 >"$FAKE/serial-SERIAL2"
check "two headsets" 1 "--serial" "$headset" deploy
check "--serial picks one" 0 "Launched" "$headset" deploy --serial SERIAL2
reset "SERIAL1 unauthorized usb:1-2"
check "unauthorized" 1 "unauthorized" "$headset" deploy
reset "SERIAL1 offline usb:1-2"
check "offline" 1 "offline" "$headset" deploy

reset
printf 'adb-SERIAL1\t_adb._tcp\t%s\n' "$ip" >"$FAKE/mdns"
check "a headset never set up is not trusted" 1 "connect setup" "$headset" connect
printf '%s\n' 192.168.1.99:5555 OTHER >"$address"
check "another headset on the network is not trusted" 1 "connect setup" "$headset" connect
not_called "never connects to it" "connect $ip"
printf '%s\n' "$ip" OTHER >"$address"
echo "$ip" >"$FAKE/reachable"
check "a stranger at the old address is refused" 1 "connect setup" "$headset" connect
called "and disconnected" "disconnect $ip"
echo "$wifi" >"$FAKE/devices"
check "a stranger already connected is ignored" 1 "Ignoring $ip" "$headset" deploy
check "unless named with --serial" 0 "Launched" "$headset" deploy --serial "$ip"
: >"$FAKE/devices"
printf '%s\n' 192.168.1.99:5555 SERIAL1 >"$address"
echo "$ip" >"$FAKE/reachable"
check "mDNS reconnect" 0 "$ip" "$headset" connect
check "address remembered" 0 "$ip" cat "$address"
: >"$FAKE/devices"; : >"$FAKE/mdns"
check "remembered address reconnect" 0 "Launched" "$headset" deploy
reset "$usb"
echo "$ip" >"$FAKE/reachable"
check "setup" 0 "cable can come out" "$headset" connect setup
called "setup opens the port" "-s SERIAL1 tcpip 5555"
reset "$usb"
echo "$ip" >"$FAKE/reachable"; echo OTHER >"$FAKE/serial-$ip"
check "setup refuses another device" 1 "Another device answered" "$headset" connect setup
check "and does not remember it" 1 "" test -e "$address"
reset "$usb"
echo "$ip" >"$FAKE/reachable"
check "setup once more" 0 "cable can come out" "$headset" connect setup
check "status" 0 "Battery:    85%" "$headset" connect status
: >"$FAKE/reachable"
check "off confirms closed" 0 "refuses connections" "$headset" connect off
check "off forgets" 1 "" test -e "$address"

reset "$usb"
echo "Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE: signatures do not match]" >"$FAKE/install"
check "signature mismatch" 1 "different debug key" "$headset" deploy
not_called "never uninstalls" "uninstall"
not_called "no launch after failure" "am start"
echo "Failure [INSTALL_FAILED_INSUFFICIENT_STORAGE]" >"$FAKE/install"
check "other failure shows adb's text" 1 "INSUFFICIENT_STORAGE" "$headset" deploy

reset "$usb"
check "deploy.sh" 0 "Success" "$vr/tools/deploy.sh" --no-launch
not_called "--no-launch" "am start"
check "deploy.sh --align" 0 "Launched" "$vr/tools/deploy.sh" --align
called "--align passes the extra" "UnityPlayerGameActivity --ez alignment true"
check "--align needs a launch" 2 "cannot go with" "$vr/tools/deploy.sh" --align --no-launch
newest="$vr/Logs/headset/session-20270101.jsonl"
check "logs.sh" 0 "$newest" "$vr/tools/logs.sh"
check "newest path alone on stdout" 0 "" bash -c '[ "$("$0" 2>/dev/null)" = "$1" ]' "$vr/tools/logs.sh" "$newest"
check "logs.sh --summary" 0 "session-20270101.jsonl: no entries" "$vr/tools/logs.sh" --summary
check "logs.sh --help" 0 "--summary" "$vr/tools/logs.sh" --help
check "logs.sh bad option" 2 "Unknown option" "$vr/tools/logs.sh" --nope
check "logs.sh --watch" 0 "" "$vr/tools/logs.sh" --watch
called "--watch follows Unity" "logcat -s Unity"
check "--crash and --save" 0 "crash-" "$vr/tools/logs.sh" --crash --save
called "--save reads the app's process" "logcat -d --pid=4321"
check "screenshot.sh" 0 ".jpg" "$vr/tools/screenshot.sh"
check "both eyes" 0 ".png" "$headset" capture screenshot --both-eyes
check "record" 0 ".mp4" "$headset" capture record 3
called "record arguments" "--crop=2064:2208:0:0 --angle=21 --no-window --no-control --time-limit=3"
check "pull newest" 0 "new.mp4" "$headset" capture pull
check "newest only" 1 "" test -e "$vr/Logs/headset/old.mp4"
check "cast right eye" 0 "" "$headset" cast --eye right
called "cast is view only" "--crop=2064:2208:2064:0 --angle=-21 --no-control"
check "old scrcpy" 1 "4.0 or newer" env FAKE_SCRCPY_VERSION=3.3 "$headset" cast
check "help lists modules" 0 "show the headset's view" "$headset" --help
check "unknown command" 2 "Unknown command" "$headset" frobnicate

[ "$failed" -eq 0 ] && echo "All tests passed." || echo "Some tests failed."
exit "$failed"
