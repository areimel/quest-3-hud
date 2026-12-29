# Curved visor HUD: design

Date: 2026-12-29. Branch: `feature/curved-visor`.

## Intent

The HUD should feel like the inside of a helmet visor, in the tradition of first-person sci-fi visor
HUDs: readouts drawn on one gently curved glass surface in front of the eyes, hugging its edges and
corners, with a clear centre. Today it is eight detached flat cards. The owner expects a significant
overhaul of layout, look, follow behaviour and profiles.

## Goals

- One curved visor surface. Anything placed on it inherits the curve with no per-widget code.
- Sections: pre-made top, bottom, edge, corner and centre regions, defined once in `Hud.Core`.
- Groups: a profile is a list of groups, each holding widgets and assigned to a section. A group
  moves between sections as one unit.
- A "locked with sway" follow mode as the default: head-locked, with a little play before the visor
  moves, then it trails and settles. Lazy, Locked and Room-pinned stay selectable.
- A visor look: thin rails and line work instead of opaque cards, legible over a real room.
- The centre stays clear, reserved for tool overlays (a later scanner reticle) and emergency alerts.

## Non-goals

- A layer tree (decided: groups are enough for now).
- The scanner tool itself. Free-form dragging. Nested groups.
- Headset verification this session: checks are EditMode tests and PlayMode pictures.

## Anti-goals

- Copying game art, fonts, icons, logos or a helmet silhouette. Conventions only.
- Text that is softer or smaller than today. Buttons the controller ray misses.
- Losing a saved profile when the format changes.

## Approaches considered

1. **Bend in the shader (chosen by the owner).** Widgets lay out flat; forked text and image shaders
   bend every vertex onto the surface. Moving elements stay correct for free. Costs two forked
   shaders and a custom ray-caster, verified only in editor pictures until a headset test.
2. Bend vertices on the CPU. Stock shaders, but every moving element must be re-bent when it moves.
3. Flat facets with curved rails drawn across them. Cheapest; readouts stay flat tiles. This is the
   fallback if approach 1 fails its spike.
4. Render the HUD to a texture on a curved mesh. Rejected: softens small text.

## Design

### Visor surface (one mapping, used by layout, shader and ray-caster)

- **Flat space:** every section canvas lies on one flat plane, the visor plane. Units are the
  existing canvas units: millimetres at 1 m. Origin is the visor centre; +u right, +v up.
- **Surface space:** a frame fixed to the HUD rig. Origin is the visor apex: the point on the centre
  line at the reference distance (1 rig unit), with the centre line tilted `CentreLinePitch` (-10
  degrees) below the rig's forward axis. +z points away from the wearer.
- **Bend:** a flat point `(u, v)` with depth offset `z` (metres, negative = nearer the wearer) maps to
  `C + (R + z) * dir(yaw = u_m / R, pitch = v_m / R)` where `u_m`, `v_m` are in metres, `R` is the
  curve radius in rig units, `C = (0, 0, -R)` and
  `dir = (sin yaw * cos pitch, sin pitch, cos yaw * cos pitch)`.
- **Radius** is a setting (`VisorSettings.CurveRadius`, 0.6 to 1.0 rig units, default 0.8). At 1.0
  the surface is centred on the eye; lower values curve visibly more.
- The same formula lives in `Hud.Core.VisorSurface` (C#) and `HudVisor.cginc` (HLSL). Both take
  their parameters from one place (`VisorSurface` values pushed as shader globals each frame).

### Sections

`SectionId { TopLeft, TopCenter, TopRight, Left, Right, BottomLeft, BottomCenter, BottomRight, Centre }`.
Each `SectionSpec` has a form (`Corner`, `Edge`, `Strip`, reusing `SlotSize`), a flat rectangle, a
flow axis, the edge it anchors to, and `OverlayOnly` (true for Centre). Readable text stays within
about +/-24 degrees of yaw. Corners and edges stack their widgets vertically from the outer edge
inward; strips flow horizontally. `SectionFlow.Arrange` gives each widget a rectangle or reports
"no room". Text is never shrunk to fit.

### Groups and profiles (format version 2)

```json
{ "version": 2, "id": "workbench", "name": "Workbench", "themeId": "aegis",
  "follow": { "mode": "Sway" },
  "groups": [
    { "id": "g1", "section": "TopLeft", "widgets": [ { "widget": "clock" }, { "widget": "battery" } ] }
  ] }
```

- Operations live in `Hud.Core.ProfileEditor`: move group, move widget, reorder, add, remove. Each
  returns success or a reason, checked against section capacity and widget fit.
- Version 1 files (`slots`) migrate on load: each slot becomes a one-widget group in the section of
  the same name. The old file is backed up before its first overwrite. Unknown section names or
  widgets are skipped, never fatal. A saved `Lazy` mode is left alone.

### Follow: locked with sway

`FollowMode.Sway`, the default for new and shipped profiles (Desk stays room-pinned). Position is
rigidly the head. Rotation is the head rotation times a small offset: per axis, a play zone, then a
critically damped spring towards the head, with a soft maximum lag. Roll is locked. The offset is
held still while a ray hovers a control or edit mode is open. Sway strength is a setting (Off, Low,
Medium, High). The maths is pure, in `Hud.Core.SwayMath`, with tests.

### Centre and alerts

The centre layer has its own strictly head-locked root (no sway, visible in every follow mode).
Alerts have priority: a routine notice never replaces an emergency. Warnings recolour their own
readout in place; only emergencies take the centre. Profile-switch notices move out of the centre
to the top strip.

### Look ("etched glass")

- No card plates or perimeter strokes on everyday readouts. Thin rails (a brow arc, a lower sill,
  short side rails) with readouts attached by ticks and brackets.
- Legibility: a dark glyph outline on all text, plus a soft-edged dark patch behind text groups
  whose opacity is a theme token and rises with a "bright room" setting.
- Type roles and sizes come from the theme. No text under 14 units; controls at least 30 units high.
- One hue family per theme; a warm "live" colour only for running or selected things; alert colour
  only for alerts.
- Left readouts align left, right readouts align right, top hangs down, bottom sits up.

## Contracts between parallel work (signatures are binding)

```csharp
// Hud.Core, Core/Layout/VisorSurface.cs. System.Numerics allowed.
public sealed class VisorSettings {            // persisted in AppState.Visor
    public float CurveRadius { get; set; } = 0.8f;      // rig units, clamp 0.6..1.0
    public void Clamp();
}
public static class VisorSurface {
    public const float CentreLinePitchDegrees = -10f;
    public const float UnitsPerMetre = 1000f;           // canvas units per rig unit
    public const float UnitsPerDegree = 17.4533f;       // arc length of 1 degree at 1 m, in units
    // flat (u, v in canvas units; depth in rig units, negative = nearer) -> surface-space point
    public static Vector3 Bend(float u, float v, float depth, float radius);
    // inverse of Bend
    public static void Unbend(Vector3 surfacePoint, float radius, out float u, out float v, out float depth);
    // first hit of a ray (surface space) with the shell at the given depth; false if it misses
    public static bool Raycast(Vector3 origin, Vector3 direction, float depth, float radius,
                               out float u, out float v, out float distance);
    // eye-relative yaw/pitch in degrees of a flat point, for comfort checks (eye at rig origin)
    public static void EyeAngles(float u, float v, float radius, out float yawDegrees, out float pitchDegrees);
}

// Hud.Core, Core/Layout/Sections.cs
public enum SectionId { TopLeft, TopCenter, TopRight, Left, Right, BottomLeft, BottomCenter, BottomRight, Centre }
public enum FlowAxis { Vertical, Horizontal }
public enum SectionAnchor { Left, Right, Top, Bottom, Centre }
public struct FlatRect { public float X, Y, Width, Height; }   // centre x, centre y, size; canvas units
public sealed class SectionSpec {
    public SectionId Id; public SlotSize Form; public FlatRect Rect;
    public FlowAxis Flow; public SectionAnchor Anchor; public bool OverlayOnly;
}
public static class SectionLayout {
    public static readonly IReadOnlyList<SectionSpec> All;
    public static SectionSpec Get(SectionId id);
    public static bool TryParse(string name, out SectionId id);    // tolerant, case-insensitive
}
public static class SectionFlow {
    public const float Gap = 6f;
    // minSizes: one (width, height) per widget in order. Returns null when they do not fit.
    public static FlatRect[] Arrange(SectionSpec spec, IReadOnlyList<FlatRect> minSizes);
}

// Hud.Core, Core/Profiles/Profile.cs
public sealed class WidgetGroup {
    public string Id { get; set; }
    public string Section { get; set; }            // SectionId name; string so unknown values survive
    public List<WidgetPlacement> Widgets { get; set; }
}
public sealed class Profile {
    public int Version { get; set; }               // 2
    public List<WidgetGroup> Groups { get; set; }
    public Dictionary<string, WidgetPlacement> Slots { get; set; }  // legacy v1 input; null after Normalise
    public IEnumerable<WidgetGroup> GroupsIn(SectionId section);
}

// Hud.Core, Core/Layout/SwayMath.cs
public sealed class SwayState { /* per-axis offset, anchor, velocity */ public void Reset(); }
public static class SwayMath {
    // deltaYaw/deltaPitch: head-local rotation since last frame, degrees. Outputs the visor's
    // offset from the head in degrees (yaw, pitch). strength 0 = rigid.
    public static void Step(SwayState state, float deltaYaw, float deltaPitch, float strength,
                            float deltaTime, out float offsetYaw, out float offsetPitch);
}
```

Shader globals, set by the rig each frame: `_HudVisorWorldToSurface` and `_HudVisorSurfaceToWorld`
(matrices), `_HudVisorRadius` (float, rig units). Forked shaders are `Hud/Visor Text` and
`Hud/Visor UI`, in `Assets/Hud/Resources/hud/shaders/`.

## Build order

1. Spike and contracts in parallel: visor shaders, mesh subdivision and ray-caster; Core surface
   and sections; Core profiles v2; Core sway; theme tokens. Gate: EditMode tests pass and a
   PlayMode picture shows sharp, visibly curved text.
2. Integration: rig on the visor plane, centre root, app rebuild from groups, widget contract, UI
   kit, alerts.
3. Widgets restyled, edit mode for groups, settings, existing bugs from the review.
4. Pictures reviewed, polish, PRD and CLAUDE.md updated, second review.

## Calls made by the builder (not decided by the owner)

- Sphere-patch surface with a tunable radius, default 0.8, centre line tilted -10 degrees.
- One canvas per section on a shared flat plane, rather than one canvas for everything, so a moving
  heading tape does not force every readout to re-batch.
- Readable text limited to about +/-24 degrees of yaw because a head-locked visor cannot be turned
  towards; outer areas carry rails and gauges only.
- Sway constants start from the comfort review: play 1.5 degrees yaw and 1.0 pitch, maximum lag 4
  and 3 degrees, spring 18 rad/s. All scale with the strength setting.
- Two alert tiers (in place, and centre).

## Left to a headset test

Text sharpness through the forked shader in stereo, whether the curve reads, sway comfort while
walking, ray accuracy at the edges, contrast over bright rooms, and 72 Hz.
