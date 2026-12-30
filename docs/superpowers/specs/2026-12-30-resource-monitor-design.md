# Resource Monitor design

Approved by the project owner on 2026-12-30.

## Context

The HUD shows battery, but nothing about how hard the Quest 3 is working. The owner wants headset health at a glance with a game-HUD look, built on **one central resource monitor that exposes a JSON feed**, so different skins can be made on top of it.

**Decided by the owner**
- One widget, with readings chosen per placement.
- The feed stays inside the HUD app for now.
- One C# file per skin. First skins: Bars (default), Dials, Trace.
- Added to the Workbench profile by default.
- Built in a git worktree off `feature/pc-companion-app`; merged and closed once automated checks pass.

**Not included:** sending the feed to the PC or the network; showing the PC's own CPU/GPU/RAM (PRD §10 item 2); centre-screen alerts for high readings; skins defined in JSON.

## Approach

```
IResourceSource -> ResourceService (1 s) -> ResourceMonitor (Core) -> ResourceSnapshot -> skins
 Quest / simulated                          rates, history, levels    = the JSON feed
```

Alternatives not chosen: separate widgets per reading (crowds the Add list), a fixed widget with no choice of readings, JSON layout skins (needs a layout engine first).

### 1. Feed (`Assets/Hud/Core/Monitor/`, plain C#, tested)
The folder is not called `Resources`, because Unity treats that name specially.
- `ResourceCatalog`: the single list of readings, with label, unit, limits and default order: `cpu, gpu, ram, temperature, storage, download, upload`.
- `ResourceMonitor`: takes raw samples and works out network speed from byte counters, 60 s of history, and a level: `Normal`, `High` or `Unknown`. It handles counter resets, clock changes and sleep gaps.
- `ResourceSnapshot`: versioned; `HudJson.Write` of it **is** the feed. Unknown values are left out of the JSON and drawn as `--`.
- Starting limits (my call, to tune on the headset):

| Reading | High when |
|---|---|
| CPU, GPU | 5 s average at or above 90%, once 5 s of samples are in |
| RAM, storage | 90% used or more |
| Temperature | Battery at 45 °C or above, or Android heat status "severe" |

A high reading clears 5 points (3 °C) below its limit, so it doesn't flicker.

### 2. Sources and service (`Runtime/Monitor/`, `Runtime/Services/ResourceService.cs`)
- `ResourceService`: one line in `HudServices.CreateAll`. Exposes `Latest` (typed) and `Json` (the same data as text, built on request). Skins read `Latest`, so nothing is parsed every second.
- `QuestResourceSource`, where each reading fails on its own:

| Reading | Source |
|---|---|
| CPU, GPU | `UnityEngine.XR.Provider.XRStats.TryGetStat` with `perfmetrics.cpuutilavg` and `perfmetrics.gpuutil` |
| RAM | `ActivityManager.MemoryInfo` |
| Storage | `StatFs`, every 60 s |
| Network | `TrafficStats` totals |
| Temperature | Battery intent plus `PowerManager.getCurrentThermalStatus`, every 5 s |

- No new package or Android permission.
- `SimulatedResourceSource` for the editor and tests, chosen by a `ResourceSources.Create()` seam like `ScanSources`.

### 3. Skins (`Runtime/Monitor/Skins/`)
- `IResourceSkin` plus a `ResourceSkins` registry. A new skin is one file plus one line.
- `BarsSkin` reuses `Ui.Gauge`/`HudBar`.
- `DialsSkin` uses a new `Ui.Dial` (`HudDial`, ring sprite from `ShapeSprites`).
- `TraceSkin` uses a new `Ui.Trace` (`HudTrace`, one mesh per graph rather than dozens of images).
- New elements use `VisorMaterials.Ui` and `VisorMeshEffect` so they bend with the visor.
- All colours and sizes come from the theme. High readings use `Ui.SetAlert` plus a mark or wording, not colour alone.
- Download and upload have no maximum, so they show a number without a gauge; Trace scales them to their recent peak.

### 4. Widget and options
- `Widgets/ResourcesWidget.cs`: thin; id `resources`, name "Resources", all three forms. Starting minimum sizes: corner 210x116, edge 210x200, strip 320x76. Readings that don't fit are dropped from the end.
- Options: `skin` (one of three) and `show` (comma-separated ids; empty means the default order).
- `WidgetDefinition` gains an optional list of options. Edit mode shows an **Options** button for a selected group whose widget has some, drawn generically in a new `SectionOptions.cs` so `SectionOverlay` stays small. Changes go through `SaveActiveProfile` and `Rebuild`, as today.
- `10-workbench.json`: add a `g-right` group holding `resources`.

### 5. Contract and PC app
- `packages/schema/hud-contract.json`: the widget, plus a new option type `enumList` with display labels.
- `packages/schema/src/contract.ts` (`WIDGET_IDS`, types) and `src/layout/editor.ts` (`optionValue` checks each id, no repeats, at least one).
- `packages/core/src/ops/profiles/reference.ts` and `edits.ts`: expose multiple choice and labels, so the CLI, MCP and chat get it too.
- `apps/desktop/renderer/screens/profiles/`: `optionControl.ts`, `WidgetInspector.tsx` (tick boxes), `names.ts` (icon, description).
- Regenerate `shipped.generated.ts` with `packages/schema/scripts/generate-shipped.ts`.
- `HudContractTests.cs` also checks option keys and values.

### 6. Docs
New `docs/resource-feed.md` (JSON shape, how to add a skin; a test parses its example). Update `PRD.md` §4, §6.3, §6.5 and §8, `apps/vr/CLAUDE.md`, and `docs/companion/protocol.md`.

## Verification
- `pnpm typecheck && pnpm test`.
- `tools/test.sh`: rates, counter reset, history, levels, unknown values, JSON round trip, contract match.
- `tools/test.sh PlayMode`: new pictures of each skin in corner, edge and strip and in all three themes, plus unknown and high states and the options menu. I look at each one.
- `tools/build.sh`: **required before merging**, because the tests don't compile the headset-only Android code.
- Check for a running Unity process before each Unity command (the other session shares 13 GB of RAM).

**Not provable without a headset:** that CPU and GPU report real values and on a 0 to 100 scale, that Horizon OS reports temperature, the cost at 72 Hz, and readability.

