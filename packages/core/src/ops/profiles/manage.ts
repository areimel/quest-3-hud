// Whole profiles: reading, creating, deleting, the active one, theme and follow settings.
import { FOLLOW_MODES, THEME_IDS, limits, themeNames } from "@quest3hud/schema/contract";
import { defaultProfile, profileSchema } from "@quest3hud/schema/documents/profile";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { shippedProfiles } from "@quest3hud/schema/shipped";
import { equalsIgnoreCase } from "@quest3hud/schema/text";
import { z } from "zod";
import { confirmation } from "../confirmation.ts";
import type { DocumentStore } from "../context.ts";
import { OpError } from "../errors.ts";
import { defineOp, defineOps } from "../types.ts";
import { profileId, profileRef } from "./inputs.ts";
import {
  activeChange,
  describeProfile,
  findProfile,
  freeProfileId,
  profileChange,
  profileDeletion,
  readLibrary,
  saveProfile,
  typedName,
} from "./library.ts";
import type { Library } from "./library.ts";
import {
  flagShape,
  isActive,
  layoutSchema,
  report,
  reportSchema,
  summarise,
  summarySchema,
  visorLayout,
} from "./view.ts";

const { nameTypedMaxLength } = limits.profile;

const name = z.string().describe(`The profile's name, cut to ${nameTypedMaxLength} characters`);
const themeId = z
  .enum(THEME_IDS)
  .describe(`A theme: ${THEME_IDS.map((id) => `${id} (${themeNames[id]})`).join(", ")}`);

/** Applies `change` to one profile, stores it and reports the result. */
async function update(
  store: DocumentStore,
  wanted: string | undefined,
  change: (profile: Profile) => Profile,
) {
  const { profile } = findProfile(await readLibrary(store), wanted);
  await saveProfile(store, profile, change(profile));
  return report(store, profile.id);
}

const setting = (range: { min: number; max: number }, what: string) =>
  z.number().min(range.min).max(range.max).optional().describe(`${what}, ${range.min} to ${range.max}`);

const { follow } = limits;

function deletableProfile(library: Library, idOrName: string) {
  const entry = findProfile(library, idOrName);
  if (entry.shipped) {
    throw new OpError("refused", `"${entry.profile.name}" is built in, so it can be reset but not deleted.`);
  }
  return entry;
}

function shippedOriginal(profile: Profile): Profile {
  const original = shippedProfiles().find((item) => equalsIgnoreCase(item.id, profile.id));
  if (!original) {
    throw new OpError("refused", `"${profile.name}" is not built in, so it cannot be reset.`);
  }
  return original;
}

export const manageOps = defineOps(
  defineOp({
    name: "profiles.list",
    summary: "List every HUD profile in the headset's order, marking the active one.",
    input: z.object({}),
    output: z.object({ profiles: z.array(summarySchema) }),
    mutates: false,
    destructive: false,
    async run(ctx) {
      const library = await readLibrary(ctx.store);
      return { profiles: library.entries.map((entry) => summarise(library, entry)) };
    },
  }),

  defineOp({
    name: "profiles.get",
    summary: "Read one HUD profile, with where each of its widgets sits on the visor.",
    input: z.object({ profileId }),
    output: z.object({ profile: profileSchema, ...flagShape, layout: layoutSchema }),
    mutates: false,
    destructive: false,
    async run(ctx, input) {
      const library = await readLibrary(ctx.store);
      const entry = findProfile(library, input.profileId);
      const { profile, shipped, modified } = entry;
      const active = isActive(library, entry);
      return { profile, shipped, modified, active, layout: visorLayout(profile) };
    },
  }),

  defineOp({
    name: "profiles.create",
    summary: "Create a new HUD profile with no widgets.",
    input: z.object({ name, themeId: themeId.optional() }),
    output: reportSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      const library = await readLibrary(ctx.store);
      const cleaned = typedName(input.name);
      const id = freeProfileId(library, cleaned);
      await ctx.store.commit([profileChange(defaultProfile(id, cleaned, input.themeId))]);
      return report(ctx.store, id);
    },
  }),

  defineOp({
    name: "profiles.duplicate",
    summary: "Copy a HUD profile, with its widgets and settings, under a new name.",
    input: z.object({
      profileId,
      name: name.optional().describe('The copy\'s name; "<name> copy" if left out'),
    }),
    output: reportSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      const library = await readLibrary(ctx.store);
      const { profile } = findProfile(library, input.profileId);
      const cleaned = typedName(input.name ?? `${profile.name} copy`);
      const id = freeProfileId(library, cleaned);
      await ctx.store.commit([profileChange({ ...profile, id, name: cleaned })]);
      return report(ctx.store, id);
    },
  }),

  defineOp({
    name: "profiles.rename",
    summary: "Change a HUD profile's name.",
    input: z.object({ profileId, name }),
    output: reportSchema,
    mutates: true,
    destructive: false,
    run: (ctx, input) => {
      const cleaned = typedName(input.name);
      return update(ctx.store, input.profileId, (profile) => ({ ...profile, name: cleaned }));
    },
  }),

  defineOp({
    name: "profiles.delete",
    summary: "Delete a profile the wearer made; built-in profiles cannot be deleted.",
    input: z.object({ profileId: profileRef }),
    output: reportSchema.extend({ deletedId: z.string() }),
    mutates: true,
    destructive: true,
    async confirm(ctx, input) {
      const { profile } = deletableProfile(await readLibrary(ctx.store), input.profileId);
      return confirmation(describeProfile(profile), { profileId: profile.id }, profile);
    },
    async run(ctx, input) {
      const library = await readLibrary(ctx.store);
      const entry = deletableProfile(library, input.profileId);
      const { id } = entry.profile;
      // The shipped profiles cannot go, so one always remains. One commit for both changes.
      const fallback = library.entries.find((other) => other !== entry)!;
      await ctx.store.commit([
        ...(equalsIgnoreCase(library.prefs.activeProfileId, id)
          ? [activeChange(library.prefs, fallback.profile.id)]
          : []),
        profileDeletion(id),
      ]);
      // Reports the profile that is active now.
      return { deletedId: id, ...(await report(ctx.store)) };
    },
  }),

  defineOp({
    name: "profiles.reset",
    summary: "Restore a built-in profile to the way it shipped, discarding changes to it.",
    input: z.object({ profileId }),
    output: reportSchema,
    mutates: true,
    destructive: true,
    async confirm(ctx, input) {
      const { profile } = findProfile(await readLibrary(ctx.store), input.profileId);
      shippedOriginal(profile);
      return confirmation(describeProfile(profile), { profileId: profile.id }, profile);
    },
    run: (ctx, input) => update(ctx.store, input.profileId, shippedOriginal),
  }),

  defineOp({
    name: "profiles.activate",
    summary: "Switch the headset to a HUD profile; it changes when the headset next syncs.",
    input: z.object({ profileId: profileRef }),
    output: reportSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      const library = await readLibrary(ctx.store);
      const { id } = findProfile(library, input.profileId).profile;
      if (library.prefs.activeProfileId !== id) {
        await ctx.store.commit([activeChange(library.prefs, id)]);
      }
      return report(ctx.store, id);
    },
  }),

  defineOp({
    name: "profiles.setTheme",
    summary: "Choose the colour and font theme of a HUD profile.",
    input: z.object({ profileId, themeId }),
    output: reportSchema,
    mutates: true,
    destructive: false,
    run: (ctx, input) =>
      update(ctx.store, input.profileId, (profile) => ({ ...profile, themeId: input.themeId })),
  }),

  defineOp({
    name: "profiles.setFollow",
    summary: "Change how a profile's visor follows the head, and its distance and size.",
    input: z.object({
      profileId,
      mode: z
        .enum(FOLLOW_MODES)
        .optional()
        .describe(`How the visor follows the head: ${FOLLOW_MODES.join(", ")}`),
      swayStrength: setting(follow.swayStrength, "Strength of the sway"),
      deadZoneDegrees: setting(follow.deadZoneDegrees, "Head turn ignored before following, degrees"),
      pitchDeadZoneDegrees: setting(follow.pitchDeadZoneDegrees, "Head tilt ignored, degrees"),
      easeSeconds: setting(follow.easeSeconds, "Seconds taken to catch up"),
      distance: setting(follow.distance, "Distance from the eyes, metres"),
      scale: setting(follow.scale, "Size multiplier"),
    }),
    output: reportSchema,
    mutates: true,
    destructive: false,
    run: (ctx, { profileId: wanted, ...changes }) =>
      update(ctx.store, wanted, (profile) => {
        const given = Object.fromEntries(
          Object.entries(changes).filter(([, value]) => value !== undefined),
        );
        return { ...profile, follow: { ...profile.follow, ...given } };
      }),
  }),
);
