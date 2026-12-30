# Resource feed

The resource feed is the headset's load, memory, storage, network speed and battery temperature, as one versioned snapshot. The Resources widget draws it through one of several skins. It is built and read only inside the HUD app. It is not sent to the PC or the network.

## Getting it

`ResourceService` (in `Runtime/Services/`) reads the device once a second, whether or not a widget shows it.

- `Latest`: the typed `ResourceSnapshot` (`Core/Monitor/ResourceSnapshot.cs`). It is never null and is a new object after each sample.
- `Json`: the same data as text, built only when asked for and cached until the next sample.

A widget gets the service with `Ctx.Service<ResourceService>()`.

```csharp
var service = Ctx.Service<ResourceService>();
ResourceSnapshot feed = service.Latest;
string json = service.Json;
```

## The feed

All seven readings are always present, in catalog order. Values the device did not give are left out, not written as `null`.

```json
{
  "version": 1,
  "atUtcMs": 1798675200000,
  "readings": [
    {
      "id": "cpu",
      "label": "CPU",
      "unit": "percent",
      "value": 47.5,
      "max": 100,
      "fraction": 0.475,
      "level": "Normal",
      "history": [0.42, 0.44, null, 0.47, 0.475]
    },
    {
      "id": "gpu",
      "label": "GPU",
      "unit": "percent",
      "value": 93,
      "max": 100,
      "fraction": 0.93,
      "level": "High",
      "history": [0.88, 0.9, 0.93]
    },
    {
      "id": "ram",
      "label": "RAM",
      "unit": "gigabytes",
      "value": 5.1,
      "max": 7.4,
      "fraction": 0.69,
      "level": "Normal",
      "history": [0.69, 0.69, 0.68]
    },
    {
      "id": "temperature",
      "label": "Temp",
      "unit": "celsius",
      "value": 38.5,
      "fraction": 0.62,
      "level": "Normal",
      "history": [0.6, 0.61, 0.62]
    },
    {
      "id": "storage",
      "label": "Storage",
      "unit": "gigabytes",
      "value": 57,
      "max": 128,
      "fraction": 0.45,
      "level": "Normal",
      "history": [0.45, 0.45, 0.45]
    },
    {
      "id": "download",
      "label": "Down",
      "unit": "bytesPerSecond",
      "value": 412000,
      "level": "Normal",
      "history": [0.12, 0.5, null, 1]
    },
    {
      "id": "upload",
      "label": "Up",
      "unit": "bytesPerSecond",
      "level": "Unknown",
      "history": [0.3, 0.6, null]
    }
  ]
}
```

| Field | Type and unit | Meaning |
| --- | --- | --- |
| `version` | integer | Shape of the feed: `ResourceSnapshot.CurrentVersion`, now 1. |
| `atUtcMs` | integer, ms since 1970 UTC | When the readings were taken. 0 before the first sample. |
| `readings` | array | The seven readings, in catalog order. |
| `id` | text | `cpu`, `gpu`, `ram`, `temperature`, `storage`, `download` or `upload`. |
| `label` | text | The short name the HUD shows. |
| `unit` | text | `percent`, `gigabytes`, `celsius` or `bytesPerSecond`. |
| `value` | number, in `unit` | The current figure. Absent when unknown. |
| `max` | number, in `unit` | The most `value` can be. 100 for CPU and GPU; the memory or storage size in GB for RAM and storage. Absent otherwise. |
| `fraction` | number, 0 to 1 | How full a gauge should be. Absent for speeds. Temperature runs from 20 °C (0) to 50 °C (1). |
| `level` | `"Normal"`, `"High"` or `"Unknown"` | Whether the reading is over its limit (below). |
| `history` | array of number or `null` | The last 60 seconds, oldest first, one point a second. Points are fractions. Speeds have no maximum, so their points are shares of the highest point in the minute, or of 100 kB/s if that is higher. |

RAM is in GiB (binary), storage in GB (decimal), as each device's own specification prints them. Speeds are in bytes per second.

### Limits

| Reading | High when | Clears when |
| --- | --- | --- |
| CPU, GPU | the 5 s average of `value` is 90% or more | the average is below 85% |
| RAM, storage | 90% or more of `max` is used | below 85% |
| Temperature | the battery is at 45 °C or more, or the thermal status is severe (3) or higher | below 42 °C, and not severe |
| Down, Up | never | |

A high reading stays high until it clears, so it does not flicker. A load can only become high once five seconds of samples are in, so one busy moment after a start or a sleep does not count.

### Null, gaps and missing values

- **A missing key** (`value`, `max` or `fraction`) means the device did not say this second. The HUD draws `--`, and `level` is `"Unknown"`, with one exception: a severe thermal status makes the temperature `"High"` even without a `value`.
- **A `null` in `history`** is a second with no reading: the device gave none, or the monitor missed that second (a gap).
- **A speed** has no value after the first sample, after a counter reset, after a count that goes backwards, or after a gap of more than 5 s (sleep). It is unknown for that second.
- **A clock set back** clears the history and the 5 s averages.

### Sources

| Reading | Source | How often |
| --- | --- | --- |
| CPU, GPU | OpenXR display statistics `perfmetrics.cpuutilavg` and `perfmetrics.gpuutil` | every second |
| RAM | `ActivityManager.MemoryInfo`: total less available | every second |
| Storage | `StatFs` on the app's data folder | every 60 s |
| Down, Up | `TrafficStats` device totals of received and sent bytes; speed from the change | every second |
| Temperature | Battery broadcast (`temperature`) and `PowerManager` thermal status | every 5 s |

The battery temperature is the battery's sensor. No per-chip temperature is available. Outside the headset, `SimulatedResourceSource` makes believable values for the editor and tests.

**Not checked on a headset yet:** that CPU and GPU report on a 0 to 100 scale (the first non-zero value is logged), that Horizon OS reports temperature and thermal status, the speed figures, and the cost at 72 Hz. The code assumes these; the first headset run settles them.

## Adding a skin

1. Add one file under `Runtime/Monitor/Skins/` that implements `IResourceSkin`.
2. Add one line to the list in `Runtime/Monitor/Skins/ResourceSkins.cs`.
3. Add the name to the `skin` option's `values` in `packages/schema/hud-contract.json`. The C# and TypeScript tests compare that list with the code.

## Adding a reading

1. `Core/Monitor/ResourceCatalog.cs`: an id constant, a `ResourceDefinition` with label, unit and limits, in the `All` list in the wanted order.
2. `Core/Monitor/ResourceSample.cs`: a field for the raw value.
3. `Core/Monitor/ResourceMonitor.cs`: a case in `Fill`.
4. Both sources: `Runtime/Monitor/QuestResourceSource.cs` reads it on the headset, and `SimulatedResourceSource.cs` makes it up.
5. `packages/schema/hud-contract.json`: the id in the `show` option's `values` and a label in its `labels`.
6. This document: the example feed must list every reading, or `ResourceFeedDocTests` fails.

## Versioning

`ResourceSnapshot.CurrentVersion` is the feed's version. Raise it when a field changes meaning or unit, so a reader can tell the old form from the new.
