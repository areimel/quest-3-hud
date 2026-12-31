# Quest HUD phone app

The Android companion of the headset. The phone runs a small server on your local network; the headset connects to it. It works beside the PC companion or without it.

**Nothing has run on a phone or a headset yet.** It is checked by tests, a simulated headset on a PC, and a debug APK that builds.

## What the first version does

- Pairs with one headset, by QR code or typed code.
- Lends the headset the phone's location, compass heading, steps, battery and signal. They feed the Location, Motion and Phone widgets, the heading strip's north and the weather's place.
- Syncs both ways: the active profile, preferences, notes, the timer, and the weather place and unit.
- Its hotspot gives the headset mobile data.

## What it does not do

- No camera video, notifications, calls, media controls, calendar, keyboard or dictation, or alarms on the phone.
- No Scan catalog, pictures or Scan descriptions; those stay between headset and PC.
- No editing of profile layouts.
- No encrypted traffic. Not on the Play Store.

## Build and install

Needs Android 10 or newer on the phone, JDK 21 and the Android SDK with platform 36 (`ANDROID_HOME`, or `local.properties`, which git ignores). Turn on USB debugging, connect the phone, then from the repo root:

| Command | Purpose |
| --- | --- |
| `cd apps/android && ./gradlew test assembleDebug` | Test and build |
| `adb install -r apps/android/app/build/outputs/apk/debug/app-debug.apk` | Install (run from the repo root) |

Commands for development are in `CLAUDE.md`.

## Checklist for the first run on a phone and headset

Build and install the current headset app too (`apps/vr/CLAUDE.md`), and the current PC app if you use it. Note anything that differs.

1. Install the APK. **See:** an app called Quest HUD.
2. Open it. **See:** tabs Status, HUD, Notes, Timer and Pair. With no headset paired, Pair says what pairing does.
3. On Status, turn on **Share with headset**. **See:** the first time, a sentence about the notification and then Android's question; after allowing, a lasting "Ready for the headset" notification.
4. On Status, look at the switches. Compass heading, Phone battery and Phone signal start on. Turn on **Location** and then **Steps**. **See:** each shows why it asks, then Android's permission question. Choose precise location. Readings may show only once the headset asks for them.
5. Turn on the phone's hotspot, with the phone not joined to any Wi-Fi, and connect the headset to it. **See:** the headset has internet through the phone.
6. On the phone, open Pair and choose **Show pairing code**. **See:** a QR code, the address and port, a typed code and the time left.
7. On the headset, open the settings panel in edit mode, open the **Phone** page and choose **Pair with phone**. Hold the phone about 25 cm from the headset. **See:** the code is read and pairing completes.
8. If the QR code does not read, choose **Type a code** on the headset and enter the address, port and code from the phone, then **Connect**. Note that the QR failed.
9. **See:** a "Phone connected" notice on the HUD, and on the phone "Connected to" the headset, then "Up to date".
10. In edit mode, add the **Location**, **Motion** and **Phone** widgets. **See:** Location shows coordinates, altitude and accuracy; Motion shows speed in km/h, today's steps and since when; Phone shows the phone's battery, network and bars. A value not known yet shows as `--`. Indoors the position may take a while.
11. Add a weather widget, with **Use phone location** on. **See:** within a few minutes it says "Phone location". Weather follows only after a move of more than 2 km; on a longer trip, check that it changes, and that it does not on a short walk.
12. Add the heading strip. Point the phone where you are looking and press **Align** on the strip. **See:** "North set from phone", and "North from phone" under the bearing. Check north against a map. Repeat with **Align** on the phone's Status tab.
13. Align while pointing the phone about 30 degrees off where you are looking, then walk straight outdoors for a minute or two, looking ahead, with Location on. **See:** north creeps back toward true; the caption stays "North from phone".
14. Close and reopen the headset app, do not press Align, and walk straight again. **See:** after some seconds the caption reads "North from walking". **Set north** still overrides it, and walking then leaves it alone until the next Align.
15. On the phone, tick and add a note line, start and pause the timer, change a preference (brightness), choose a weather place and unit, and change the active profile. **See:** the HUD follows each. The weather place shows once **Use phone location** is off.
16. Do the reverse: make the same kinds of change on the headset. **See:** the phone's screens follow. A list made on the headset appears on the phone.
17. Pair the PC as well (Headset in the PC app, the **PC** page on the headset), all on one network. **See:** the phone stays paired. An edit made on the phone appears in the PC app through the headset, and the reverse.
18. Switch from home Wi-Fi to the phone's hotspot and back, without pairing again. On home Wi-Fi the phone is joined to the router; for the hotspot, disconnect the phone from Wi-Fi, start the hotspot and join the headset to it. **See:** "Phone connected" again each time, within a minute or so. If not, try **Reconnect** on the Phone page and note it.
19. With phone and headset on a shared Wi-Fi network, look at Status. **See:** a warning that traffic is not encrypted, and that location is not being shared. The Location widget shows `--`. Turn on **Share location on Wi-Fi networks**. **See:** the position appears. Turn it off again unless you trust the network.
20. Lock the phone and put it in a pocket for ten minutes. **See:** readings on the HUD keep updating.
21. Press **Stop** on the notification. **See:** the notification goes, the switch in the app is off, the HUD says "Phone disconnected" and the widgets "No phone".
22. Share for an hour with the screen off. Note the battery drop on the phone and on the headset, and whether the phone felt warm.

## Known limits

- Traffic is not encrypted, and messages after the handshake are not signed. Anyone on the same network can read notes and, if shared, your location; anyone who can alter traffic can alter documents. The typed code is weaker than the QR code.
- Before a phone is paired, the headset app and the PC app must both be updated.
- Steps are counted only while sharing is on.
- The phone cannot create, rename or delete note lists.
- The mobile generation (4G or 5G) may be blank.
- If the PC's and the phone's clocks are more than 10 minutes apart, an older edit can later win over a newer one (protocol section 10).
- Reading a QR code from a phone screen is untested.
- The newest edit wins for a whole document: two edits to one note list made apart keep only the later.
