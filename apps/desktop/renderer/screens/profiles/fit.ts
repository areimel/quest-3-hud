// The same placement rules the headset applies, for menus and the palette, which need an
// answer at once. Drags ask the service (`profiles.checkFit`).
import { canHold, canHoldGroup } from "@quest3hud/schema/layout/editor";
import type { FitResult } from "@quest3hud/schema/layout/editor";
import { PLACEABLE_SECTION_IDS } from "@quest3hud/schema/documents/profile";
import type { Profile } from "@quest3hud/schema/documents/profile";
import type { SectionId } from "./types";

const reasonOf = (result: FitResult): string | null => (result.ok ? null : result.reason);

export const widgetRefusal = (profile: Profile, section: SectionId, widget: string): string | null =>
  reasonOf(canHold(profile, section, widget));

export const groupRefusal = (profile: Profile, section: SectionId, groupId: string): string | null =>
  reasonOf(canHoldGroup(profile, section, groupId));

export const fitsSomewhere = (profile: Profile, widget: string): boolean =>
  PLACEABLE_SECTION_IDS.some((section) => !widgetRefusal(profile, section, widget));
