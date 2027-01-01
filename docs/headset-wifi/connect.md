# Connect over Wi-Fi

You need the cable once after each restart. Everything else can run over Wi-Fi. Run commands from `apps/vr`.

## First setup

**Documented, not tested**: developer mode and the USB prompt. Sources: [mobile device setup](https://developers.meta.com/horizon/documentation/native/android/mobile-device-setup/), [Use ADB](https://developers.meta.com/horizon/documentation/native/android/ts-adb/).

1. Join or create a developer organisation and verify your Meta account. Meta's page lists the other conditions.
2. In the Meta Horizon phone app, open the headset, then Headset Settings, then Developer Mode, and turn it on.
3. Connect the headset by USB-C with a data cable. Put the headset on. At the USB debugging prompt, tick "Always allow from this computer" and accept.
4. Check the PC sees it: `adb devices`. The headset should be listed as `device`.

Then, with the cable still in:

**Tested**

```
tools/headset/headset.sh connect setup
```

This opens port 5555 and connects. The cable can come out. The same steps by hand are `adb tcpip 5555`, then `adb connect <headset-ip>:5555`.

Setup saves the address and the headset's serial number in `~/.config/quest3hud/headset`. Every worktree shares that file. Reconnecting only accepts that serial number, so run `connect setup` again for a different headset.

To see the address later:

**Tested**

```
tools/headset/headset.sh connect status
```

It prints the connection type, address, model, OS, battery, power state and whether the headset is worn.

## Daily use

**Tested**: reconnecting by the saved address. With a wrong address saved, the PC found the headset over mDNS in about 3 s.

```
tools/headset/headset.sh connect
```

You rarely need this: every other command reconnects by itself first. Deploy, logs and capture work on the same connection. Use `--serial <id>` or set `HEADSET_SERIAL` when more than one headset is connected.

## After a restart

**Tested**: a restart closes port 5555. The port stays closed after unlocking. Plug in the cable and run `connect setup` again.

## Sleep

**Tested**:

- Unplugging the cable does not drop the connection.
- Taking the headset off puts it in standby. Unplugged, it kept answering for about 2 minutes, then stopped. With the cable in, it was still answering over Wi-Fi while asleep. `adb devices` still listed it as `device`.
- Putting it back on restored the same connection by itself in about 5 s.

The scripts wait for a reply, and if there is none they say the headset is probably asleep.

**Not tested**: keeping the headset awake off the head.

```
adb shell am broadcast -a com.oculus.vrpowermanager.prox_close
adb shell am broadcast -a com.oculus.vrpowermanager.automation_disable
```

The first keeps it awake. The second hands the proximity sensor back. **Documented, not tested**: [Meta XR Operator](https://developers.meta.com/vr/documentation/unity/meta-xr-operator/quest/). Meta's MVDH page says that with the sensor off, the battery drains faster. Source: [MVDH basic usage](https://developers.meta.com/horizon/documentation/native/android/ts-mqdh-basic-usage/).

## Turning it off

**Tested**:

```
tools/headset/headset.sh connect off
```

This closes port 5555. Later connection attempts are refused. USB comes back in about 3 s. The command also forgets the headset, so the next `connect setup` needs the cable. Use it on any network you do not trust.

## Android wireless debugging (tested, not used)

**Tested**: `adb shell settings put global adb_wifi_enabled 1` started a TLS service on a random port, advertised as `_adb-tls-connect`. `adb connect <headset-ip>:<port>` worked with the key already approved, without a pairing code. After a restart the setting was back to 0 and the service was gone. So this is not a cable-free route after a restart. The scripts do not use it.

**Documented, not tested**: to turn it off, `adb shell settings put global adb_wifi_enabled 0`. Source: [quest-keepalive](https://github.com/leonsilicon/quest-keepalive).

## Troubleshooting by symptom

- **"probably asleep"** or **"is not answering"**: put the headset on, or press its power button. **Tested**: the connection returned by itself about 5 s after it was put on.
- **"unauthorized"**: put the headset on and accept the USB debugging prompt with "Always allow". **Documented, not tested**: [Use ADB](https://developers.meta.com/horizon/documentation/native/android/ts-adb/).
- **"offline"**: wake the headset, or unplug and plug in again. `adb reconnect offline` resets offline devices. **Documented, not tested**: [adb man page](https://android.googlesource.com/platform/packages/modules/adb/+/HEAD/docs/user/adb.1.md).
- **"Connection refused" on port 5555** after it worked before: the headset restarted. **Tested**. Use the cable and `connect setup`.
- **USB not seen at all**: run `lsusb | grep 2833`. ID 2833 is Oculus VR, Inc., and a connected Quest 3 shows up as `2833:5012` or `2833:5013`. **Tested.** If nothing is listed, the PC does not see the headset at all, so it is not a permission problem. Wake the headset, then try another data cable and port. Source for the cable advice: [Use ADB](https://developers.meta.com/horizon/documentation/native/android/ts-adb/).
- **Not on the same network**: the PC and the headset must be on the same Wi-Fi. Some access points and firewalls block adb. **Documented, not tested**: [Android adb](https://developer.android.com/tools/adb). The script's message says the same.
- **VPN on the PC**: Meta says a VPN can block adb. Disconnect it and try again. **Documented, not tested**: [MVDH troubleshooting](https://developers.meta.com/horizon/documentation/unity/ts-mqdh-troubleshooting/).
- **Router client isolation** (guest or some mesh Wi-Fi): can stop the PC reaching the headset even though both have internet. Not tested here, and we have no source for a check command yet.
- **More than one headset**: the script stops and lists the serial numbers. Pick one with `--serial <id>`.
- **A phone is also plugged in**: the scripts ignore it and look only for Quest models.
- **A different headset was set up**: reconnect refuses it. Run `connect setup` with the new headset by cable.

See [README.md](README.md) for the security rules.
