// The profiles and themes the headset ships, typed. The data comes from shipped.generated.ts.
import { defaultFollow, cleanProfile } from "./documents/profile.ts";
import type { Profile, ProfileDraft, UnplacedGroup } from "./documents/profile.ts";
import type { ShippedProfileId, ThemeId } from "./contract.ts";
import { shippedProfilesRaw, shippedThemesRaw } from "./shipped.generated.ts";
import type { ShippedGroupRaw, ShippedProfileRaw, ShippedTheme } from "./shipped.generated.ts";

export type { ShippedTheme } from "./shipped.generated.ts";

function toGroup(group: ShippedGroupRaw): UnplacedGroup {
  return {
    id: group.id,
    section: group.section,
    widgets: group.widgets.map(({ widget, options }) => ({ widget, options: { ...options } })),
  };
}

/** The file as a draft: missing follow fields take their defaults, missing options become `{}`. */
function toDraft(raw: ShippedProfileRaw): ProfileDraft {
  return {
    id: raw.id,
    name: raw.name,
    themeId: raw.themeId,
    follow: { ...defaultFollow(), ...raw.follow },
    groups: raw.groups.map(toGroup),
  };
}

/** Every shipped profile, cleaned, in file-name order. Each call returns new objects. */
export function shippedProfiles(): Profile[] {
  return shippedProfilesRaw.map((raw) => cleanProfile(toDraft(raw)));
}

export function shippedProfile(id: ShippedProfileId): Profile {
  const profile = shippedProfiles().find((candidate) => candidate.id === id);
  if (!profile) throw new Error(`The headset ships no profile ${id}.`);
  return profile;
}

/** Every shipped theme, in file-name order. Themes are read-only data; each call returns copies. */
export function shippedThemes(): ShippedTheme[] {
  return shippedThemesRaw.map((theme) => ({ ...theme }));
}

export function shippedTheme(id: ThemeId): ShippedTheme {
  const theme = shippedThemesRaw.find((candidate) => candidate.id === id);
  if (!theme) throw new Error(`The headset ships no theme ${id}.`);
  return { ...theme };
}
