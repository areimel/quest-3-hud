# Build, install, logs and debugging

Build with `tools/build.sh`, then deploy over Wi-Fi. Run commands from `apps/vr`.

## Build

```
tools/build.sh
tools/build.sh --dev
```

Without an option the build is not a development build. `--dev` makes a development build with debugging on. The build takes about 8 minutes. The APK is `apps/vr/Builds/quest3hud.apk`. Sources: [build.sh](../../apps/vr/tools/build.sh), [apps/vr/CLAUDE.md](../../apps/vr/CLAUDE.md).

## Install and launch

**Tested**: deploy over Wi-Fi. The 182 MB APK installed in about 10 s and the app launched.

```
tools/headset/headset.sh deploy
```

**Tested**: `adb install -r` keeps the saved profiles. An APK with the same version code (1) is accepted.

- `tools/deploy.sh` is a shortcut for the same command.
- `tools/headset/headset.sh deploy <apk>` installs another APK. **Tested.**
- `tools/headset/headset.sh deploy --no-launch` installs without starting the app.

The launch uses the activity `<app-id>/com.unity3d.player.UnityPlayerGameActivity`. The app id is `APP_ID` in [common.sh](../../apps/vr/tools/headset/lib/common.sh).

## Signing keys

Updates only install when the new APK has the same signing certificate as the installed app. **Documented, not tested**: [Android app signing](https://developer.android.com/studio/publish/app-signing).

- An APK built on another PC, or in a container, usually has a different debug key. It cannot update the installed app. The failure is `INSTALL_FAILED_UPDATE_INCOMPATIBLE`. The script's message on that failure has not been tested on a device.
- Uninstalling first lets the install go through, but it erases the app's saved data. The script never uninstalls for you.
- Debug keys are created per machine at `$HOME/.android/debug.keystore`. **Documented, not tested**: [Android app signing](https://developer.android.com/studio/publish/app-signing). To keep updates working across PCs, copy one keystore to every PC and back it up. **Documented, not tested.**
- `tools/build.sh` signs with that same file: its certificate matches the app on the headset. **Tested.** To check an APK, run `apksigner verify --print-certs <apk>` from the Android SDK build tools and compare the SHA-256 lines.
- Never commit a keystore or an APK. The repo ignores `*.keystore` and `/apps/vr/[Bb]uilds/`. `CLAUDE.md` says never to commit `*.apk`.

## Logs

**Tested**:

```
tools/headset/headset.sh logs
```

This pulls the session logs into `apps/vr/Logs/headset/` and prints the newest file's path.

**Tested**, each as its own command:

```
tools/headset/headset.sh logs --watch     # Unity lines, live
tools/headset/headset.sh logs --perf      # VrApi performance lines, live
tools/headset/headset.sh logs --crash     # save the crash buffer
tools/headset/headset.sh logs --save      # save the running app's logcat
```

`logs --summary` pulls and then summarises the newest file with `tools/log_summary.py`.

The performance line is written about once a second. It reports frame rate, timing, tearing, stale frames, CPU and GPU levels, and temperature. **Documented, not tested**: [Meta logcat stats](https://developers.meta.com/vr/documentation/unity/ts-logcat-stats).

## Crashes

**Tested**: `logs --crash` saves the crash buffer.

**Not tested**: native crash tombstones and `adb bugreport`. Sources: [AOSP debugging](https://source.android.com/docs/core/tests/debug), [bug reports](https://developer.android.com/studio/debug/bug-report).

**Not tested**: symbolicating a native crash. In Unity, set Build Profiles, Android, Debug Symbols to Public or Debugging, with Zip output. Symbols must come from the exact build that crashed. Then run `ndk-stack -sym <dir> -dump crash.txt`. Sources: [Unity symbols](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/android/developing/testing-and-debugging/symbols), [ndk-stack](https://developer.android.com/ndk/guides/ndk-stack).

## Unity profiler

**Not tested**. The profiler over Wi-Fi needs a Development Build with Autoconnect Profiler. Source: [profile on Android](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/android/developing/testing-and-debugging/profile-on-an-android-device).

**Not tested**: a tunnel with `adb forward tcp:34999 localabstract:Unity-<app-id>`. The source documents it for USB only.

**Not tested**: record a profile to a file by passing Unity arguments through the `unity` extra of `am start`, for example `-profiler-enable -profiler-log-file <path.raw>`. Source: [profiler command-line arguments](https://docs.unity.com/en-us/engine/6000.3/manual/analysis/profiler/command-line-arguments). The file needs the Unity editor to open.

## Script debugging

**Not tested**. Build a Development Build with Script Debugging on, then attach from Rider or VS Code. The port is chosen by the player and written to logcat. Rider can also find the player by UDP multicast, on the same subnet only. Sources: [managed code debugging](https://docs.unity.com/en-us/engine/6000.3/manual/programming-environment/environment-and-tools/debugging-and-diagnostics/managed-code-debugging), [Rider troubleshooting](https://www.jetbrains.com/help/rider/Troubleshooting-debugging-Unity-players.html).

## Quest performance tools

All **Documented, not tested**:

- `ovrgpuprofiler` runs in `adb shell`. Source: [ovrgpuprofiler](https://developers.meta.com/vr/documentation/unity/ts-ovrgpuprofiler/).
- OVR Metrics Tool is switched on and off with `adb shell am broadcast`. Source: [OVR Metrics Tool](https://developers.meta.com/vr/documentation/unity/ts-ovrmetricstool/).
- `metavr perf`. Meta's release notes say its performance analysis does not work on Linux. Source: [metavr 1.10.0](https://developers.meta.com/vr/downloads/package/meta-vr-cli/1.10.0/).

For Perfetto, Meta's guide uses the Developer Hub app, which is documented for Windows and macOS. Source: [Perfetto guide](https://developers.meta.com/vr/documentation/unity/ts-perfettoguide).

See [connect.md](connect.md) if the connection drops, and [cast-and-record.md](cast-and-record.md) for screenshots and video.
