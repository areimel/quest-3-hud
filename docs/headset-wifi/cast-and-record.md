# Live view, screenshots and recordings

For the headset's view on the PC, use `cast`. For a still, use `capture screenshot`. For video, use `capture record`, or record in the headset and pull the file. Run commands from `apps/vr`.

## Which method

| Need | Command | Label |
| --- | --- | --- |
| Live view on the PC | `headset.sh cast` | Tested |
| One-view still | `headset.sh capture screenshot` | Tested |
| Both eyes, still | `headset.sh capture screenshot --both-eyes` | Tested |
| Video through scrcpy | `headset.sh capture record [seconds]` | Tested |
| Video through adb | `adb shell screenrecord <file.mp4>` | Tested |
| Headset's own recorder | start it in the headset, then `headset.sh capture pull` | Tested |
| Start the headset's recorder from the PC | not possible (see below) | Tested (failed) |
| Browser casting, Meta Developer Hub | not tested | Documented, not tested |

Sources for the last row: [Meta Developer Hub media](https://developers.meta.com/horizon/documentation/native/android/ts-mqdh-media/) documents Windows and macOS only. Browser casting has no source for Linux.

## Commands

**Tested**:

```
tools/headset/headset.sh cast
tools/headset/headset.sh capture screenshot
tools/headset/headset.sh capture screenshot --both-eyes
tools/headset/headset.sh capture record 15
tools/headset/headset.sh capture pull
```

What each produces:

- **One-view screenshot**: a 1440 x 1440 jpg showing passthrough and the HUD. It is saved under `apps/vr/Logs/`.
- **Both-eyes screenshot**: a 4128 x 2208 png with both eyes, tilted, and passthrough. It takes up to about 10 s. It can be blank while the app loads, or right after another capture. Try again.
- **Record**: scrcpy video, default 15 s, no sound. It is saved under `apps/vr/Logs/`.
- **Pull**: copies the newest recording from `/sdcard/Oculus/VideoShots` into `apps/vr/Logs/headset/`.

**Not tested**: `capture pull --all` copies every recording. Source: [capture.sh](../../apps/vr/tools/headset/modules/capture.sh). **Not tested**: `cast --control` lets the mouse and keyboard reach the headset. Source: [cast.sh](../../apps/vr/tools/headset/modules/cast.sh).

## Headset's own recorder

**Tested**: `capture pull` copied a recording that had been started in the headset. Use this route when you need sound.

**Tested, failed**: starting it from the PC. `adb shell setprop debug.oculus.enableVideoCapture 1` did nothing. The START_RECORDING action was refused.

**Tested**: the headset's own screenshot service shows passthrough and the HUD in its one-view screenshot.

## Sound

**Tested**: recordings have no sound. Both `--audio-source=output` (the default) and `playback` fail on this OS. The scripts pass `--no-audio`.

## scrcpy install

**Tested**, the install we did:

- The official scrcpy v5.2 Linux x86_64 tarball from the [v5.2 release](https://github.com/Genymobile/scrcpy/releases/tag/v5.2).
- SHA-256 `b5a13b73dd82d39dd2816b68e28c2f1ef8944d116b29b21b7f0ffd4cda174a9d`.
- Unpacked to `~/.local/opt`.
- A small wrapper at `~/.local/bin/scrcpy` sets `ADB` to the Android SDK's `adb`, so scrcpy and the scripts use the same `adb`. The scripts call `adb` from the PATH (see [common.sh](../../apps/vr/tools/headset/lib/common.sh)).

Ubuntu's scrcpy 1.25 is too old. Version 4.0 fixed a flicker when mirroring Quest headsets. Source: [v4.0 release](https://github.com/Genymobile/scrcpy/releases/tag/v4.0). The scripts refuse scrcpy older than 4.0.

## Eyes, crop and angle

The scripts crop one eye out of the combined frame and rotate it level. **Tested**: these values are level on our headset.

| Eye | Crop | Angle |
| --- | --- | --- |
| left (default) | `2064:2208:0:0` | 21 |
| right | `2064:2208:2064:0` | -21 |
| both | none | none |

The frame is 4128 x 2208. Values can change with the Horizon OS version, and Quest 3 and Quest 3S need different crops. Source: [scrcpy issue 6897](https://github.com/Genymobile/scrcpy/issues/6897).

`--eye both` sends no crop and no angle. `HEADSET_CROP` and `HEADSET_ANGLE` are ignored for it.

**Documented, not tested**: to override the crop or angle for one run, set the environment variables `HEADSET_CROP=W:H:X:Y` and `HEADSET_ANGLE=<degrees>`. The crop is applied before the angle. Source: [scrcpy video options](https://github.com/Genymobile/scrcpy/blob/v5.2/doc/video.md). A crop outside the frame makes scrcpy stop with `Crop Rect ... exceeds the input area`. Source: [scrcpy issue 6897](https://github.com/Genymobile/scrcpy/issues/6897).

**Not tested**: the values on any other headset or after an OS update. Check the level after each OS update.

## Known faults

- Crop values differ between headsets and OS versions. Open issue: [scrcpy 6897](https://github.com/Genymobile/scrcpy/issues/6897).
- Flashing on Linux was fixed by upgrading scrcpy. Source: [scrcpy 6735](https://github.com/Genymobile/scrcpy/issues/6735).
- A crop flickered with a pre-release Horizon OS build. Source: [scrcpy 5913](https://github.com/Genymobile/scrcpy/issues/5913).
- Meta support said it cannot support scrcpy, because scrcpy relies on hidden Android features that OS updates can break. Source: [scrcpy 5913](https://github.com/Genymobile/scrcpy/issues/5913).
- Screenshots and recordings can be blank while the app loads. **Tested.**

## Privacy

Captures show the room and any people in it. They are saved to `apps/vr/Logs/`, which git ignores. Look at a capture before you share it, and do not commit it.

See [connect.md](connect.md) to set up the connection and [README.md](README.md) for the security rules.
