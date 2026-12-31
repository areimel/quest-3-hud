# Phone feed

The phone feed is what a paired phone tells the headset: location, compass heading, steps, battery and signal. It arrives over the phone link (`docs/companion/protocol.md`, section 12, which is the wire contract).

It is **held in memory only**: never stored, never forwarded to the PC, never logged. One exception: while the weather follows the phone, the forecast request carries the phone's position, rounded to 2 decimals (about 1 km), to Open-Meteo. The link itself is not encrypted.

## Getting it

`PhoneSensorService` (in `Runtime/Services/`) holds the latest readings, whether or not a widget shows them.

- `Latest`: the typed `PhoneSnapshot` (`Core/Phone/PhoneSnapshot.cs`). It is never null and is a new object after each change. A group that is unknown is null, and so is a field the phone did not send.
- `IsPresent`: false means there is no phone.
- `NorthSource` and `NorthYawDegrees`: where north is (below).

A widget gets the service with `Ctx.Service<PhoneSensorService>()` and formats values with `PhoneFormat`.

```csharp
var phone = Ctx.Service<PhoneSensorService>();
PhoneLocation where = phone.Latest.Location;
string text = phone.IsPresent ? PhoneFormat.Coordinates(where) : "No phone";
```

The service reads an `IPhoneSource`: `LinkPhoneSource` in the app, `SimulatedPhoneSource` in scene tests.

## The message

The phone sends `sensors.data` at most once a second, and only the groups subscribed to (the values here are made up).

```json
{
  "type": "sensors.data",
  "v": 1,
  "atMs": 1798675200000,
  "location": {
    "lat": 10.1234,
    "lon": 20.5678,
    "accuracyM": 8,
    "altitudeM": 35,
    "speedMps": 1.4,
    "courseDeg": 92,
    "fixMs": 1798675199500
  },
  "heading": { "magneticDeg": 88.5, "trueDeg": 90, "accuracy": "high" },
  "steps": { "today": 4210, "sinceMs": 1798664400000 },
  "battery": { "percent": 72, "charging": false },
  "signal": { "network": "cell", "generation": "5g", "bars": 3 }
}
```

`v` must be 1 and `atMs` is the phone's clock. Groups and fields are optional; unknown ones are ignored. A message with any value out of range, or another `v`, is dropped whole and the link stays up.

| Group | Field | Unit and range |
| --- | --- | --- |
| `location` | `lat`, `lon` | degrees, -90 to 90 and -180 to 180; both or neither |
| | `accuracyM` | m, 0 to 100000 |
| | `altitudeM` | m, -1000 to 20000 |
| | `speedMps` | m/s, 0 to 500 |
| | `courseDeg` | degrees, 0 to 360: direction of travel |
| | `fixMs` | ms, phone clock: when the fix was taken |
| `heading` | `magneticDeg`, `trueDeg` | degrees, 0 to 360: where the top of the phone points |
| | `accuracy` | `low`, `medium` or `high` |
| `steps` | `today` | count, 0 to 1000000, while sharing was on |
| | `sinceMs` | ms, phone clock: when today's count began |
| `battery` | `percent` | 0 to 100 |
| | `charging` | true or false |
| `signal` | `network` | `none`, `wifi` or `cell` |
| | `generation` | `2g` to `5g`, on a cell network only |
| | `bars` | 0 to 4 |

## Stale and missing

- A group is dropped 5 s after it last arrived (headset clock), counted from when the headset received it, not from when the app got round to it. A new group replaces the whole of the old one.
- A position whose fix is over 15 minutes old (`PhoneMonitor.IsFixOld`, three times `slowLocationIntervalMs`) is not shown as current: the Location widget and the speed read `--`. Without `fixMs`, the same position again keeps the time it first arrived.
- `--` on the HUD means the value is unknown: not sent, or stale.
- `No phone` means no phone is paired, none has connected since the app started, or the link has been down for more than 5 s. A shorter dropout goes unnoticed. The notices "Phone connected" and "Phone disconnected" follow the same rule.

## What is asked for

The headset subscribes (`sensors.sub`) only to what the widgets on the HUD need; a widget left out for lack of room asks for nothing. It looks once a second, after a rebuild and after each reconnect.

| Widget on the HUD | Toggle it needs | Groups | Location rate |
| --- | --- | --- | --- |
| Location | | location | live |
| Motion | | location, steps | live |
| Phone | | battery, signal | |
| Heading strip | Use phone north | location, heading | live |
| Weather | Use phone location | location | slow |

The rate is `slow` (low power) only when weather is the one thing that needs the location. Both toggles are on the Phone settings page, are on by default and stay on the headset.

## North

Three sources, in `NorthCorrection` (`Core/Phone/`):

- **By hand.** "Set north" on the heading strip. It drops the phone's north, and walking does not correct it until the next Align. After a restart a saved hand-set north is still drawn, and walking may correct it.
- **Align.** The button on the heading strip or in the phone app: north is head yaw less the phone's bearing (`trueDeg`, else `magneticDeg`), so point the phone where you are looking. While the headset has a subscription, the phone sends a `heading` reading before its `sensors.align` (it waits up to 1.5 s for one), whether or not `heading` was asked for. With no subscription it sends only the `sensors.align`, so there is no reading to align with.
- **Walking.** A fix counts when the speed is 1.0 to 4.0 m/s, the accuracy 20 m or better and the fix at most 5 s old; it is taken that you look where you walk. With no north from the phone, 8 fixes in a row (no gap over 10 s) all within 20° of their mean set it. After that, a fix within 45° of north nudges it by 5% of the difference, at most 1°. A north learnt by walking is replaced when the latest fix and the mean of 8 agreeing fixes both disagree with it by more than 45°.

Forgetting or unpairing the phone drops the north it gave; the hand-set north is drawn again.

With **Use phone north** off, the hand-set north is used.

## Weather's place

While **Use phone location** is on, the weather is fetched for the phone's position (`PhonePlace`) and the widget says "Phone location".

- A fix is used if its accuracy is 5 km or better and it is under 30 minutes old.
- The place moves, and the forecast is fetched again, only when a fix is more than 2 km from it.
- 30 minutes after the last usable fix, the chosen place returns. So it does when the toggle is off, or after a restart. Forgetting or unpairing the phone brings the chosen place back at once; the 30 minutes are only for a phone that is paired but silent.
- The position is never saved as the chosen place.

## Adding a group

1. `packages/schema/hud-contract.json`: the name in `sensorGroups` and its fields in `sensorFields`; cases in `packages/schema/vectors/sensors.json`; `docs/companion/protocol.md`.
2. All three languages: the TypeScript schema, the C# below and the Kotlin app (`apps/android`), which reads and sends it.
3. `Core/Phone/`: a class and a property in `PhoneSnapshot.cs`, the name in `PhoneGroups`, the read in `PhoneSensorReader.cs`, and its place in `PhoneMonitor.cs`.
4. `PhoneWants.cs`: which widget asks for it. `SimulatedPhoneSource.cs`: made-up values.
5. This document: the example must hold every group, or `PhoneFeedDocTests` fails.

## Not checked on hardware

Nothing here has run on a headset or a phone: pairing and reconnecting over a hotspot, how accurate the compass and the walking correction are, how often real fixes arrive at either rate, battery cost on the phone, and readability of the widgets.
