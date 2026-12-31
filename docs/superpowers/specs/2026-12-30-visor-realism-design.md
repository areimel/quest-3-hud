# Visor realism: making the HUD look like light inside a helmet

Date: 2026-12-30 · Status: approved direction C (range of looks), picked by the owner 2026-12-30

## Why

The HUD works, but it reads as flat vector UI pasted on the view: thin lines, text with a dark
halo, nothing emitting light, no glass, no motion beyond a fade. The owner wants it to feel like a
real heads-up display projected inside a helmet, in the manner of Metroid Prime, Halo, Cyberpunk
2077 and Evgeny Rodygin's Space Marine HUD for *Secret Level*. The menus and tools should feel
like part of the same instrument, and there should be more looks and options to choose from.

## Goals, non-goals, anti-goals

- **Goals:** emitted-light look (glow, bloom falloff); a sense of glass and helmet around the
  view; display texture (scanlines, grain, colour fringing); richer instrument shapes; brief
  event motion; clearer menus; noticeably better existing themes plus more dramatic new ones;
  per-effect options.
- **Non-goals:** new widgets or data sources; sound work; changes to the wire protocol beyond new
  preference fields; full-screen post-processing.
- **Anti-goals:** anything that hurts legibility or comfort (constant blinking, moving noise over
  text, clutter in the centre of the view); copying a game's assets, logos, fonts or exact
  layouts; effects that cannot be switched off; breaking "a theme is one JSON file".

## What the references do (techniques, not assets)

| Source | What makes it read as a real visor |
| --- | --- |
| *Secret Level* 40k HUD | A thick chamfered frame with deliberate breaks; dense small data blocks; halftone and checker fills; `+` registration marks on a grid; ruler ticks; phosphor bloom and visible scanlines; whole-HUD colour change for alarm (green to red); banner that glitches in |
| Metroid Prime (Remastered) | The helmet itself is visible at the rim; elements sit on a curved surface and are larger and softer toward the edge; thick translucent bars with bright cores; a second, dimmer layer behind the first gives depth; arcs and rings rather than boxes |
| Halo (Infinite and helmet concepts) | Very little in the centre; a bright curved brow bar; faint visor-edge contour lines; gauges tilted to follow the glass; cool cyan light with white-hot cores |
| Cyberpunk 2077 | One accent hue plus a warning hue; thin frames with a solid tab on one side; tiny caption labels over values; chromatic split and slice glitch on events; scan overlays with corner brackets and hex/dot grids |

Common thread: **bright core, soft falloff, on dark or tinted glass, with a frame that implies a
helmet, and texture that implies a display.**

## Constraints

- Quest 3, passthrough, 72 Hz (13.9 ms). Passthrough cannot be read or restyled, and full-screen
  post-processing is expensive on the headset, so **every effect lives in the HUD's own shaders
  and geometry**. No bloom pass, no render textures for the HUD (they soften small text).
- The HUD is built from code; themes are one JSON file; widgets take everything from
  `ThemeTokens` and `Ui`.
- Comfort rules stand: nothing constantly blinking, effects brief and switchable off, centre kept
  clear, text never below the size floor.
- Development is without a headset view; looks are judged from `tools/test.sh PlayMode` pictures
  and confirmed by the owner on the headset at the end. Frame time is unverified until then.

## Approaches considered

1. **Full-screen post-processing** (URP bloom, film grain, chromatic aberration). Closest to how
   games do it, but it costs most on the Quest, blooms nothing useful over passthrough video and
   cannot be tuned per element. Rejected.
2. **Render the HUD to a texture and post-process that.** One place for every effect, real blur
   for bloom, but softens small text (already rejected for the curve) and adds a full extra pass.
   Rejected.
3. **Effects inside the HUD's two forked shaders plus dedicated glass geometry.** Glow is drawn as
   part of each element (soft sprite skirts and a coloured text underlay, blended additively);
   scanlines, grain and fringing are a few instructions in the fragment shader driven by global
   values; glass, vignette and motes are a few extra quads. Cheapest, sharp text, per-theme
   control. **Chosen.**

## Design

### 1. Effect foundation (`HudVisorFx.cginc`, used by both visor shaders)

All values are shader globals set once per rebuild from the theme and the wearer's settings, so no
material or widget carries effect state.

- **Emission:** HUD colour is blended partly additively (premultiplied alpha with reduced alpha),
  so it brightens the room behind it like projected light instead of painting over it.
- **Glow:** text gets a second, wide, theme-coloured soft layer; shapes get a soft skirt baked
  into their generated sprites. Strength and reach are tokens.
- **Scanlines:** a fine horizontal modulation in visor-surface space (so it bends with the glass
  and does not swim with head movement). Amplitude is low on text.
- **Grain:** static-per-frame-band hash noise on the glow and fills, updated a few times a second,
  never on text cores.
- **Fringe:** a small red/blue offset that grows toward the visor edge (sprites only; text keeps
  a single sample to stay sharp).
- **Pulse:** one global 0..1 value that events (alert, scan lock, theme switch) kick and that
  decays in well under a second; shaders use it for a brightness surge and a slice offset.

### 2. Glass and helmet (`VisorGlass`, drawn by `HudRig`)

- A faint tinted **glass** layer with an edge vignette, darker toward the rim.
- **Rim shapes:** heavier chamfered frame segments at the far edges, outside the comfort area,
  suggesting the helmet opening. Per theme: none, light or heavy.
- **Smudge and reflection:** a very faint tiling detail texture (CC0 or generated) on the glass.
- **Motes:** a small capped pool of drifting specks near the rim; sparks on alert and scan lock.

### 3. Instrument kit (`Ui` and `ShapeSprites`)

New shared elements every widget can use: tick rulers, corner brackets, registration marks,
halftone and checker fills, caption-over-value tags, bars with bright cores and segment gaps,
arc gauges. The three planned signature motions (segment refill, slice glitch, type-on) become
entrance styles selectable by the theme's `enter` token.

### 4. Menus and tools

Settings, edit mode, catalog and scan readout share one dialog chrome (frame with tab, title
strip, bracket corners). Rows get clear hover and selected states; numeric rows become sliders;
settings are grouped into short pages. No behaviour changes.

### 5. Themes and options

- New `ThemeTokens` fields for each effect, all clamped. Existing themes are retuned to use them.
- New themes, each one JSON file.
- New preferences: **Glow**, **Display texture** (scanlines and grain), **Glass** and **Motes**,
  each off / low / full, beside the existing Effects master switch. Added through
  `hud-contract.json` so the headset, desktop app, CLI and MCP agree.

## Look directions (the owner picked C)

- **A. Clean projected light.** Halo and Metroid Prime: bright cores, wide soft glow, quiet glass,
  almost no scanlines or grain. Safest for legibility; least dramatic.
- **B. Worn display.** The 40k reference everywhere: heavy scanlines, grain, bloom and a chunky
  frame on every theme. Most dramatic; the three themes converge on one feel and small text
  suffers most.
- **C. One engine, a range of looks (recommended).** Every effect is a dial. Aegis becomes clean
  projected light, Neon Fault gets Cyberpunk-style fringe and glitch, Phosphor becomes a soft CRT,
  and the new themes turn the dials up: a heavy gothic-industrial visor in the 40k manner and the
  amber Brass Survey explorer visor. Fits "improve the existing themes and add more dramatic ones".

## Left to the builder

Exact token names and ranges, sprite generation details, the number of motes, slider mechanics,
and how the dialog chrome is shared, within the project's rules (`apps/vr/CLAUDE.md`).

## Proof

Before and after pictures from `tools/test.sh PlayMode` for every theme and menu; EditMode tests
for token clamping and the contract; `pnpm typecheck && pnpm test`; a headset checklist for the
owner, including frame time.
