// `prefs` (protocol 5.6): preferences shared by every profile, placed as in AppState.
import { z } from "zod";
import { DEFAULT_PROFILE_ID, defaults, effectLevelSchema, limits } from "../contract.ts";
import type { EffectLevel } from "../contract.ts";
import { isSafeId } from "../ids.ts";
import { cleanSetting, rangeSchema, safeIdSchema } from "./shared.ts";

const effectDefaults = {
  glow: defaults.prefs.glow as EffectLevel,
  displayTexture: defaults.prefs.displayTexture as EffectLevel,
  glass: defaults.prefs.glass as EffectLevel,
  motes: defaults.prefs.motes as EffectLevel,
};

export const prefsSchema = z.object({
  activeProfileId: safeIdSchema,
  use24Hour: z.boolean(),
  brightness: rangeSchema(limits.prefs.brightness),
  effectsEnabled: z.boolean(),
  soundEnabled: z.boolean(),
  brightRoom: z.boolean(),
  visor: z.object({ curveRadius: rangeSchema(limits.prefs.curveRadius) }),
  // Optional on the wire: a peer that leaves one out keeps its own value, and the PC reads the default.
  glow: effectLevelSchema.default(effectDefaults.glow),
  displayTexture: effectLevelSchema.default(effectDefaults.displayTexture),
  glass: effectLevelSchema.default(effectDefaults.glass),
  motes: effectLevelSchema.default(effectDefaults.motes),
});

export type Prefs = z.output<typeof prefsSchema>;

export function defaultPrefs(): Prefs {
  return { ...structuredClone(defaults.prefs), ...effectDefaults };
}

export function cleanPrefs(prefs: Prefs): Prefs {
  return {
    activeProfileId: isSafeId(prefs.activeProfileId) ? prefs.activeProfileId : DEFAULT_PROFILE_ID,
    use24Hour: prefs.use24Hour,
    brightness: cleanSetting(prefs.brightness, limits.prefs.brightness),
    effectsEnabled: prefs.effectsEnabled,
    soundEnabled: prefs.soundEnabled,
    brightRoom: prefs.brightRoom,
    visor: { curveRadius: cleanSetting(prefs.visor.curveRadius, limits.prefs.curveRadius) },
    // A document stored before these existed has none of them.
    glow: prefs.glow ?? effectDefaults.glow,
    displayTexture: prefs.displayTexture ?? effectDefaults.displayTexture,
    glass: prefs.glass ?? effectDefaults.glass,
    motes: prefs.motes ?? effectDefaults.motes,
  };
}
