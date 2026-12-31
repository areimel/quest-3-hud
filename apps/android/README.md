# Quest HUD phone app

The Android companion of the headset. The phone runs a small server on your local network; the headset connects to it. It works beside the PC companion or without it.

**Nothing has run on a phone or a headset yet.** It is checked by tests, a simulated headset on a PC, and a debug APK that builds.

## What the first version does

- Pairs with one headset, by QR code or typed code.
- Lends the headset the phone's location, compass heading, steps, battery and signal. They feed the Location, Motion and Phone widgets, the heading strip's north and the weather's place.
- Syncs both ways: the active profile, preferences, notes, the timer, and the weather place and unit. Note lists can be created, renamed and deleted on the phone.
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
3. On Status, turn on **Share with headset**. **See:** the first time, a sentence about the notification and then Android's question; after allowing, a lasting "Ready for the headset" notification. Rotate the phone while the question is showing (this works only the first time it is asked). **See:** sharing still turns on after you answer.
4. On Status, look at the switches. Compass heading, Phone battery and Phone signal start on. Turn on **Location** and then **Steps**. **See:** each shows why it asks, then Android's permission question. Choose precise location. Readings may show only once the headset asks for them.
5. Turn on the phone's hotspot, with the phone not joined to any Wi-Fi, and connect the headset to it. **See:** the headset has internet through the phone, and Status shows no warning about a shared Wi-Fi network. If it does, note it: the phone did not recognise its own hotspot.
6. Turn **Share with headset** off. On the phone, open Pair and choose **Show pairing code**, then **Cancel**. **See:** sharing and the notification go off again, and stay off after you close and reopen the app.
7. Show a code again with sharing off and let the five minutes run out, once with the app open and once with the screen off. **See:** sharing and the notification go off.
8. Turn **Share with headset** on first, show a code, then **Cancel**. **See:** sharing stays on. Turn it off again.
9. With sharing off, choose **Show pairing code**. **See:** a QR code, the address and port, a typed code and the time left. The Status switch shows on while the code is up.
10. With the code showing, move the phone between a Wi-Fi network and its hotspot. **See:** the QR code goes, the new address shows, and the screen says the network changed. Move back. **See:** the QR code returns. **Cancel** when done.
11. Where the phone allows Wi-Fi and hotspot at once, turn both on and show a code. **See:** two addresses.
12. Show a code. On the headset, open the settings panel in edit mode, open the **Phone** page, choose **Type a code** and enter a wrong code three times. **See:** the phone says the typed code is locked, and the QR code is still there.
13. On the headset, choose **Pair with phone**. Hold the phone about 25 cm from the headset. **See:** the code is read and pairing completes.
14. If the QR code does not read, cancel, show a new code, choose **Type a code** on the headset and enter the address, port and code from the phone, then **Connect**. Note that the QR failed.
15. **See:** a "Phone connected" notice on the HUD, and on the phone "Connected to" the headset, then "Up to date". Close and reopen the phone app. **See:** sharing is still on.
16. On the Pair screen, **Forget headset**, turn sharing off, show a code and pair again with the typed code. **See:** sharing stays on, and comes back after you close and reopen the app.
17. In edit mode, add the **Location**, **Motion** and **Phone** widgets. **See:** Location shows coordinates and accuracy, plus altitude on a phone with Android 14 or newer; Motion shows speed in km/h, today's steps and since when; Phone shows the phone's battery, network and bars. A value not known yet shows as `--`. Indoors the position may take a while.
18. Add a weather widget, with **Use phone location** on. **See:** within a few minutes it says "Phone location". Weather follows only after a move of more than 2 km; on a longer trip, check that it changes, and that it does not on a short walk.
19. Add the heading strip. Point the phone where you are looking and press **Align** on the strip. **See:** "North set from phone", and "North from phone" under the bearing. Check north against a map. Repeat with **Align** on the phone's Status tab.
20. Align while pointing the phone about 30 degrees off where you are looking, then walk straight outdoors for a minute or two, looking ahead, with Location on. **See:** north creeps back toward true; the caption stays "North from phone".
21. Close and reopen the headset app, do not press Align, and walk straight again. **See:** after some seconds the caption reads "North from walking". **Set north** still overrides it, and walking then leaves it alone until the next Align.
22. On the phone, tick and add a note line, start and pause the timer, change a preference (brightness), choose a weather place and unit, and change the active profile. **See:** the HUD follows each. The weather place shows once **Use phone location** is off.
23. Do the reverse: make the same kinds of change on the headset. **See:** the phone's screens follow. A list made on the headset appears on the phone.
24. On the phone's Notes screen, create a list, rename it and delete it. Add a notes widget on the headset for a list, then rename that list on the phone. **See:** the headset follows each change, and the widget still shows the renamed list.
25. On the phone, open a line to edit it, remove that line on the headset, then **Save**. **See:** the phone offers **Add as new line**, and your text is not lost.
26. Remove two lines quickly, then tap **Undo**. **See:** the second line comes back.
27. Type a new line with your usual keyboard, with autocorrect on, and do not add it. **See:** no letters are dropped and the cursor does not jump. Switch to another app, have Android close this one (for example from the developer options), and reopen it. **See:** the same list is open with your text still there.
28. Pair the PC as well (Headset in the PC app, the **PC** page on the headset), all on one network. **See:** the phone stays paired. An edit made on the phone appears in the PC app through the headset, and the reverse.
29. Switch from home Wi-Fi to the phone's hotspot and back, without pairing again. On home Wi-Fi the phone is joined to the router; for the hotspot, disconnect the phone from Wi-Fi, start the hotspot and join the headset to it. **See:** "Phone connected" again each time, within a minute or so. If not, try **Reconnect** on the Phone page and note it.
30. With phone and headset on a shared Wi-Fi network, look at Status. **See:** a warning that traffic is not encrypted, and that location is not being shared. The Location widget shows `--`. Turn on **Share location on Wi-Fi networks**. **See:** the position appears. Turn it off again unless you trust the network.
31. Lock the phone and put it in a pocket for ten minutes. **See:** readings on the HUD keep updating. Then, with the phone still locked, close the headset app for a few minutes and open it again. **See:** it reconnects. If it does not, unlock the phone and note whether that helps.
32. In Android's settings, change Quest HUD's location from precise to approximate and return to the app. **See:** Status says the location is approximate, and the headset's position follows. Set it back to precise.
33. Press **Stop** on the notification. **See:** the notification goes, the switch in the app is off, the HUD says "Phone disconnected" and the widgets "No phone".
34. Share for an hour with the screen off. Note the battery drop on the phone and on the headset, and whether the phone felt warm.

If the headset cannot connect over the hotspot at all, note it. The phone accepts a connection only on an address it offers, and it offers none on an interface it takes for mobile data or a tunnel.

## Known limits

- Traffic is not encrypted, and messages after the handshake are not signed. Anyone on the same network can read notes and, if shared, your location; anyone who can alter traffic can alter documents. The typed code is weaker than the QR code.
- Before a phone is paired, the headset app and the PC app must both be updated.
- Steps are counted only while sharing is on.
- The phone recognises its own hotspot by the name of the network interface. A hotspot it does not recognise counts as shared Wi-Fi, so location is withheld unless "Share location on Wi-Fi networks" is on. A joined Wi-Fi network that Android does not list, on an interface named like a hotspot, would be taken for the hotspot.
- Altitude is sent only on Android 14 or newer.
- A device on the same network that keeps opening new connections can still compete with the headset for the 8 places held for connections that have not yet proved who they are. Holding them silently no longer works: a connection that says nothing for 2 seconds, or does not finish proving itself within 10 seconds, gives up its place when the places are full.
- Typed-code pairing has not been timed on the headset. If working out the code's key takes it longer than 10 seconds while all 8 places are taken, that attempt is cut off; pair again or use the QR code.
- The headset sends its id, model and app version before the phone has proved itself, so another device at a remembered address can learn them (protocol section 10).
- Whether the headset reconnects while the phone is locked and no headset is connected is untested.
- After you change which SIM carries mobile data, the signal reading may still be the old SIM's (untested).
- If Android refuses the location type for the sharing service, the notification may still say location is shared (untested).
- Rotating the phone may lose the Undo for a removed line (untested).
- Typing in the notes field with an on-screen keyboard is untested; characters could drop or the cursor jump.
- If the phone fails to save that sharing is off, sharing comes back at the next launch.
- At start-up the app waits for its database, so a slow or damaged one delays or stops the app.
- The mobile generation (4G or 5G) may be blank.
- If the PC's and the phone's clocks are more than 10 minutes apart, an older edit can later win over a newer one (protocol section 10).
- Reading a QR code from a phone screen is untested.
- The newest edit wins for a whole document: two edits to one note list made apart keep only the later.
