# VR app on the headset as "VR HUD - dev"

**Why:** the owner wants to find and launch the app easily on the Quest 3 while testing, under a name and icon that mark it as the development version.

**Decisions (owner):**

- Name on the headset: "VR HUD - dev".
- Icon: Iconify `fluent:headset-vr-24-filled` in orange, on near-black.
- The application id stays `com.areimel.quest3hud`, so an update keeps the saved settings, notes and pairings.

**Approach:** `AppIdentity.Apply()` sets the name and every Android icon slot from code on each APK build, as `ScanBuildSettings` does for its settings.

Considered and not chosen:

- Editing `ProjectSettings.asset` by hand: 18 icon slots, easy to break.
- A separate development application id: it could sit beside a release version, but it starts with no saved data. Reconsider with the first release version.

**Not in scope:** renaming the project or the desktop and phone companions (they stay "Quest 3 HUD"), and a Meta release channel, which is what it would take to list the app with Store apps instead of under Unknown Sources.

**Builder's choices:** orange `#FF8A00`, background `#0B0E13`, and an ordinary optimised build rather than Unity's development build, so speed on the headset is realistic.
