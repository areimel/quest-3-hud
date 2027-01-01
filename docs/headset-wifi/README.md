# Quest 3 over Wi-Fi

## Short answer

Plug the headset in once and run `tools/headset/headset.sh connect setup` from `apps/vr`. Then unplug it. Deploy, logs, screenshots, recordings and the live view then work over Wi-Fi.

A restart closes the connection. Plug in again and run `connect setup` again.

## Which page to open

| Need | Page |
| --- | --- |
| First setup, daily use, restarts, sleep, turning it off, symptoms | [connect.md](connect.md) |
| Build, install, launch, logs, crashes, profiler, script debugging, signing keys | [deploy-and-debug.md](deploy-and-debug.md) |
| Live view, screenshots, recordings, scrcpy install, crop and angle | [cast-and-record.md](cast-and-record.md) |

## Labels

Every command and procedure in these pages has one label.

- **Tested**: done on our Quest 3, Horizon OS 210, Android 14, on 2027-01-01.
- **Documented, not tested**: taken from the source linked next to it. We have not run it on our headset.

Anything without a label describes the repo's scripts. `tools/headset/tests/run.sh` checks those against a fake headset. Things we do not know are written as unknown.

## What works and what does not

Tested to work over Wi-Fi: `connect setup`, `connect status`, `connect off`, `deploy`, `logs` (pull, `--watch`, `--perf`, `--crash`, `--save`), `capture screenshot`, `capture screenshot --both-eyes`, `capture record`, `capture pull`, `cast`, and `adb shell screenrecord`.

Tested not to work:

- Starting the headset's own recorder from the PC. `setprop debug.oculus.enableVideoCapture 1` did nothing, and the START_RECORDING action was refused. Start the recorder in the headset, then use `capture pull`.
- Sound in scrcpy recordings. Both `--audio-source=output` (default) and `playback` fail on this OS, so recordings have no sound.
- A cable-free route after a restart. See [connect.md](connect.md).

Not tested: the items listed in each page under "Not tested". That includes the Unity profiler over Wi-Fi, script debugging, bug reports, the proximity-sensor override, and browser casting.

## Update routes

We use Wi-Fi adb. Tested: a 182 MB APK installed in about 10 s over a Wi-Fi 6E link at 2401 Mbps. `adb install -r` kept the saved profiles. It does not upload anything to a store and does not change the signing key.

The other routes, all **Documented, not tested**:

- **Meta release channel (ALPHA).** Needs a Meta developer organisation, a release signature, a version code that always rises, and a manifest that meets Meta's rules. Moving from the debug-signed install changes the signature, so the app would probably have to be uninstalled first, which loses its data. Sources: [release channels](https://developers.meta.com/vr/resources/publish-release-channels/), [manifest](https://developers.meta.com/vr/resources/publish-mobile-manifest/).
- **In-app updater.** Android allows a self-install without a user prompt only under conditions listed in the PackageInstaller docs. Meta bars `REQUEST_INSTALL_PACKAGES` from store and channel uploads. Whether Horizon OS shows or skips the prompt is unknown. Sources: [PackageInstaller](https://developer.android.com/reference/android/content/pm/PackageInstaller.SessionParams#setRequireUserAction(int)), [prohibited permissions](https://developers.meta.com/horizon/resources/permissions-prohibited/).
- **Install on the headset.** A file manager app can install an APK without a PC. Meta had an earlier app with the same feature removed. Use it only as a fallback. Source: [UploadVR](https://www.uploadvr.com/vr-android-file-manager-quest-install-apks-without-a-pc/).

## Why not metavr

Meta's `metavr` CLI can connect over Wi-Fi, install, capture and read logs. We do not use it because essential telemetry is always collected. `metavr telemetry disable` keeps only essential telemetry, so it cannot be turned off. Its performance analysis also has a known fault on Linux. Sources: [metavr environment](https://developers.meta.com/vr/essentials/metavr-environment), [metavr CLI reference](https://github.com/meta-quest/agentic-tools/blob/main/docs/metavr-cli.md), [metavr 1.10.0](https://developers.meta.com/vr/downloads/package/meta-vr-cli/1.10.0/).

## How the scripts are laid out

```
apps/vr/tools/headset/
  headset.sh      entry point: reads --serial, runs one command
  lib/common.sh   app id, paths, finding the headset, Wi-Fi reconnect
  lib/scrcpy.sh   scrcpy version check and view options
  modules/        one file per command: connect, deploy, logs, capture, cast
  tests/run.sh    tests against fake adb and scrcpy; no device is touched
```

Run every command from `apps/vr`. `tools/headset/headset.sh --help` lists the commands. `<command> --help` shows that command's options. The usage text is the reference.

The short wrappers `tools/deploy.sh`, `tools/logs.sh` and `tools/screenshot.sh` only call `headset.sh`.

To add a command, create one file in `modules/` named after it. It needs a `# summary:` line, a `usage()` function and a `run()` function. Use `require_device` and `device_adb` from `lib/common.sh` instead of calling `adb` directly. Then run `tools/headset/tests/run.sh`; it takes a few seconds and needs no headset.

## Security

- Wi-Fi adb on port 5555 is not encrypted. Any computer the headset has already approved connects without a prompt. Source: [quest-keepalive](https://github.com/leonsilicon/quest-keepalive).
- Use trusted networks only. Do not use public or shared Wi-Fi.
- Run `tools/headset/headset.sh connect off` when you finish. It closes the port (tested) and forgets the address.
- The headset's address and serial number are saved in `~/.config/quest3hud/headset`, outside the repo. Do not share that file.
- Reconnecting accepts only the headset that was set up by cable, by serial number. A serial number can be faked, so this prevents mix-ups rather than a determined attacker.
- Do not install an app by uninstalling the old one first: that erases its saved data.
- Captures show the room and any people in it. They are saved to `apps/vr/Logs/`, which git ignores. Look at a capture before you share it. Never commit captures, APKs or keystores.

## Sources

- Meta, Use ADB: https://developers.meta.com/horizon/documentation/native/android/ts-adb/
- Meta, mobile device setup: https://developers.meta.com/horizon/documentation/native/android/mobile-device-setup/
- Android, adb: https://developer.android.com/tools/adb
- adb man page: https://android.googlesource.com/platform/packages/modules/adb/+/HEAD/docs/user/adb.1.md
- AOSP, adb Wi-Fi: https://android.googlesource.com/platform/packages/modules/adb/+/HEAD/docs/dev/adb_wifi.md
- quest-keepalive: https://github.com/leonsilicon/quest-keepalive
- Meta XR Operator (Quest): https://developers.meta.com/vr/documentation/unity/meta-xr-operator/quest/
- Meta, MVDH troubleshooting: https://developers.meta.com/horizon/documentation/unity/ts-mqdh-troubleshooting/
- Meta, MVDH basic usage: https://developers.meta.com/horizon/documentation/native/android/ts-mqdh-basic-usage/
- Android, app signing: https://developer.android.com/studio/publish/app-signing
- USB ID database: http://www.linux-usb.org/usb-ids.html
