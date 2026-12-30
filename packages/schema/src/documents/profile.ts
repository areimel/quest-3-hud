// `profile/<id>` (protocol 5.3). The clean rules follow Profile.Normalise.
import { z } from "zod";
import { DEFAULT_THEME_ID, SECTION_IDS, followModeSchema, limits } from "../contract.ts";
import type { PlaceableSectionId } from "../contract.ts";
import { flat, truncate } from "../text.ts";
import { cleanSetting, rangeSchema, safeIdSchema } from "./shared.ts";

export const PLACEABLE_SECTION_IDS = SECTION_IDS.filter((id) => id !== "Centre") as [
  PlaceableSectionId,
  ...PlaceableSectionId[],
];

/** The follow mode of a new profile (`FollowSettings` in FollowMath.cs). */
const DEFAULT_FOLLOW_MODE = "Sway";
/** Placement options that stay on each side and are not part of the synced body. */
const LOCAL_OPTIONS: Readonly<Record<string, readonly string[]>> = { notes: ["page"] };

const optionsSchema = z.record(z.string(), z.string()).superRefine((options, context) => {
  const entries = Object.entries(options);
  const tooBig = (origin: "string" | "array", maximum: number) =>
    context.addIssue({ code: "too_big", origin, maximum, input: options });
  if (entries.length > limits.placementMaxOptions) tooBig("array", limits.placementMaxOptions);
  for (const [key, value] of entries) {
    if (key.length === 0) context.addIssue({ code: "custom", message: "an option key is empty" });
    if (key.length > limits.optionKeyMaxLength) tooBig("string", limits.optionKeyMaxLength);
    if (value.length > limits.optionValueMaxLength) tooBig("string", limits.optionValueMaxLength);
  }
});

export const widgetPlacementSchema = z.object({
  widget: z.string().min(1).max(limits.widgetIdMaxLength),
  options: optionsSchema,
});

const groupShape = {
  id: z.string().min(1).max(limits.groupIdMaxLength),
  widgets: z.array(widgetPlacementSchema).min(1).max(limits.groupMaxWidgets),
};

export const widgetGroupSchema = z.object({ ...groupShape, section: z.enum(PLACEABLE_SECTION_IDS) });
/** A group naming a section that cannot hold it: kept, never shown. */
export const unplacedGroupSchema = z.object({
  ...groupShape,
  section: z.string().max(limits.sectionNameMaxLength),
});

export const followSchema = z.object({
  mode: followModeSchema,
  swayStrength: rangeSchema(limits.follow.swayStrength),
  deadZoneDegrees: rangeSchema(limits.follow.deadZoneDegrees),
  pitchDeadZoneDegrees: rangeSchema(limits.follow.pitchDeadZoneDegrees),
  easeSeconds: rangeSchema(limits.follow.easeSeconds),
  distance: rangeSchema(limits.follow.distance),
  scale: rangeSchema(limits.follow.scale),
});

export const profileSchema = z
  .object({
    version: z.literal(limits.profile.version),
    id: safeIdSchema,
    name: z.string().min(1).max(limits.profileNameWireMaxLength),
    themeId: z.string().min(1).max(limits.profileNameWireMaxLength),
    follow: followSchema,
    groups: z.array(widgetGroupSchema).max(limits.profileMaxGroups),
    unplaced: z.array(unplacedGroupSchema).max(limits.profileMaxGroups).optional(),
  })
  .superRefine((profile, context) => {
    const all = [...profile.groups, ...(profile.unplaced ?? [])];
    if (new Set(all.map((group) => group.id)).size !== all.length) {
      context.addIssue({ code: "custom", path: ["groups"], message: "two groups have one id" });
    }
  });

export type WidgetPlacement = z.output<typeof widgetPlacementSchema>;
export type WidgetGroup = z.output<typeof widgetGroupSchema>;
export type UnplacedGroup = z.output<typeof unplacedGroupSchema>;
export type FollowSettings = z.output<typeof followSchema>;
export type Profile = z.output<typeof profileSchema>;

/** A profile before cleaning: sections may be any text. Every `Profile` is one. */
export type ProfileDraft = Omit<Profile, "groups" | "unplaced" | "version"> & {
  version?: number;
  groups: readonly UnplacedGroup[];
  unplaced?: readonly UnplacedGroup[] | undefined;
};

/** `g-<section in lowercase>`, then `-2`, `-3`, the first not in `used`. */
export function freeGroupId(section: string, used: ReadonlySet<string>): string {
  const stem = truncate(`g-${section.toLowerCase()}`, limits.groupIdMaxLength - 4);
  let id = stem;
  for (let n = 2; used.has(id); n++) id = `${stem}-${n}`;
  return id;
}

export function defaultFollow(): FollowSettings {
  const { follow } = limits;
  return {
    mode: DEFAULT_FOLLOW_MODE,
    swayStrength: follow.swayStrength.default,
    deadZoneDegrees: follow.deadZoneDegrees.default,
    pitchDeadZoneDegrees: follow.pitchDeadZoneDegrees.default,
    easeSeconds: follow.easeSeconds.default,
    distance: follow.distance.default,
    scale: follow.scale.default,
  };
}

/** A new profile with no widgets. */
export function defaultProfile(id: string, name: string, themeId: string = DEFAULT_THEME_ID): Profile {
  return { version: limits.profile.version as 2, id, name, themeId, follow: defaultFollow(), groups: [] };
}

function cleanFollow(follow: FollowSettings): FollowSettings {
  const ranges = limits.follow;
  return {
    mode: follow.mode,
    swayStrength: cleanSetting(follow.swayStrength, ranges.swayStrength),
    deadZoneDegrees: cleanSetting(follow.deadZoneDegrees, ranges.deadZoneDegrees),
    pitchDeadZoneDegrees: cleanSetting(follow.pitchDeadZoneDegrees, ranges.pitchDeadZoneDegrees),
    easeSeconds: cleanSetting(follow.easeSeconds, ranges.easeSeconds),
    distance: cleanSetting(follow.distance, ranges.distance),
    scale: cleanSetting(follow.scale, ranges.scale),
  };
}

function cleanPlacement({ widget, options }: WidgetPlacement): WidgetPlacement {
  // An own-property check, so a widget named "constructor" does not reach Object.prototype.
  const local = Object.hasOwn(LOCAL_OPTIONS, widget) ? (LOCAL_OPTIONS[widget] ?? []) : [];
  const kept = Object.entries(options)
    .filter(([key]) => key.length > 0 && key.length <= limits.optionKeyMaxLength && !local.includes(key))
    .slice(0, limits.placementMaxOptions)
    .map(([key, value]) => [key, truncate(value, limits.optionValueMaxLength)]);
  return { widget, options: Object.fromEntries(kept) };
}

/** Drops unusable widgets and the groups that are then empty. */
function tidy(groups: readonly UnplacedGroup[]): UnplacedGroup[] {
  return groups
    .map((group) => ({
      id: group.id,
      section: group.section,
      widgets: group.widgets
        .filter(({ widget }) => widget.length > 0 && widget.length <= limits.widgetIdMaxLength)
        .slice(0, limits.groupMaxWidgets)
        .map(cleanPlacement),
    }))
    .filter((group) => group.widgets.length > 0);
}

/** Gives every group without a usable, unique id one derived from its section. */
function assignGroupIds(groups: UnplacedGroup[]): void {
  const used = new Set<string>();
  const unnamed = groups.filter(({ id }) => {
    if (id.length === 0 || id.length > limits.groupIdMaxLength || used.has(id)) return true;
    used.add(id);
    return false;
  });
  for (const group of unnamed) {
    group.id = freeGroupId(group.section, used);
    used.add(group.id);
  }
}

const isPlaceable = (group: UnplacedGroup): group is WidgetGroup =>
  (PLACEABLE_SECTION_IDS as readonly string[]).includes(group.section);

export function cleanProfile(draft: ProfileDraft): Profile {
  const listed = tidy(draft.groups);
  const set = tidy(draft.unplaced ?? []);
  assignGroupIds([...listed, ...set]);
  const groups = listed.filter(isPlaceable).slice(0, limits.profileMaxGroups);
  const unplaced = [...set, ...listed.filter((group) => !isPlaceable(group))]
    .slice(0, limits.profileMaxGroups)
    .map((group) => ({ ...group, section: truncate(group.section, limits.sectionNameMaxLength) }));
  const maxName = limits.profileNameWireMaxLength;
  return {
    version: limits.profile.version as 2,
    id: draft.id,
    name: flat(draft.name, maxName) || draft.id,
    themeId: truncate(draft.themeId, maxName) || DEFAULT_THEME_ID,
    follow: cleanFollow(draft.follow),
    groups,
    ...(unplaced.length > 0 ? { unplaced } : {}),
  };
}
