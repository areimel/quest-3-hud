// `prefs` (protocol 5.6): preferences shared by every profile, placed as in AppState.
import { z } from "zod";
import { DEFAULT_PROFILE_ID, defaults, limits } from "../contract.ts";
import { isSafeId } from "../ids.ts";
import { cleanSetting, rangeSchema, safeIdSchema } from "./shared.ts";

export const prefsSchema = z.object({
  activeProfileId: safeIdSchema,
  use24Hour: z.boolean(),
  brightness: rangeSchema(limits.prefs.brightness),
  effectsEnabled: z.boolean(),
  soundEnabled: z.boolean(),
  brightRoom: z.boolean(),
  visor: z.object({ curveRadius: rangeSchema(limits.prefs.curveRadius) }),
});

export type Prefs = z.output<typeof prefsSchema>;

export function defaultPrefs(): Prefs {
  return structuredClone(defaults.prefs);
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
  };
}
