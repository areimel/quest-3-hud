# Quest HUD phone app

The Android companion of the headset. The phone runs the server (protocol: `docs/companion/protocol.md`, section 12), the headset connects, syncs profiles, notes, timer, weather and preferences, and reads the phone's sensors.

| Module | Holds |
| --- | --- |
| `link/` | Plain Kotlin/JVM: protocol, documents, sync, server, and a test server for a PC |
| `app/` | The Android app (Jetpack Compose) |

## Build

Needs JDK 17 or newer and the Android SDK with platform 36 (`ANDROID_HOME`, or `local.properties`, which git ignores). Run from the repo root:

```sh
apps/android/gradlew -p apps/android :link:test :app:testDebugUnitTest assembleDebug
```

## Install on a phone

Turn on USB debugging, connect the phone, then:

```sh
adb install -r apps/android/app/build/outputs/apk/debug/app-debug.apk
```

## Run the server on the PC

For testing without a phone. It listens on 127.0.0.1 only.

```sh
apps/android/gradlew -q --console=plain -p apps/android :link:run --args="--port 0 --code 7K3M9QXT --data-dir /tmp/q3hud-phone"
```

It prints `READY <port>`, then takes one command a line: `put <docId> <body JSON>`, `get <docId>`, `align`, `quit`.
