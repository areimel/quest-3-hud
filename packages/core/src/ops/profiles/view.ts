// What the profile operations return: a summary, and the visor as the headset would show it.
import {
  flowAxisSchema,
  followModeSchema,
  sectionIdSchema,
  sections,
} from "@quest3hud/schema/contract";
import { followSchema } from "@quest3hud/schema/documents/profile";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { arrangeSection } from "@quest3hud/schema/layout/flow";
import type { WidgetRef } from "@quest3hud/schema/layout/flow";
import { sectionRect, visorBounds } from "@quest3hud/schema/layout/sections";
import { equalsIgnoreCase } from "@quest3hud/schema/text";
import { z } from "zod";
import type { DocumentStore } from "../context.ts";
import { findProfile, readLibrary } from "./library.ts";
import type { Library, ProfileEntry } from "./library.ts";

export const rectSchema = z.object({
  x: z.number(),
  y: z.number(),
  width: z.number(),
  height: z.number(),
});

const formSchema = z.enum(["Corner", "Edge", "Strip"]);

const widgetRefShape = {
  groupId: z.string(),
  index: z.int(),
  widget: z.string(),
  options: z.record(z.string(), z.string()),
};
const widgetRefSchema = z.object(widgetRefShape);

export const layoutSchema = z.object({
  /** Around every section; canvas units, centre and size, +y up. */
  bounds: rectSchema,
  sections: z.array(
    z.object({
      id: sectionIdSchema,
      form: formSchema,
      flow: flowAxisSchema,
      /** Never holds widgets. */
      overlayOnly: z.boolean(),
      rect: rectSchema,
      placed: z.array(z.object({ ...widgetRefShape, form: formSchema, rect: rectSchema })),
      /** Left out by the headset for lack of room. */
      overflow: z.array(widgetRefSchema),
      /** Unknown widgets and ones with no form for this section. */
      unsupported: z.array(widgetRefSchema),
    }),
  ),
});

export const flagShape = {
  shipped: z.boolean(),
  modified: z.boolean(),
  active: z.boolean(),
};

export const summarySchema = z.object({
  id: z.string(),
  name: z.string(),
  themeId: z.string(),
  follow: followSchema.extend({ mode: followModeSchema }),
  widgetCount: z.int(),
  ...flagShape,
});

/** A profile and its visor, as every editing operation returns it. */
export const reportSchema = z.object({ profile: summarySchema, layout: layoutSchema });

export const isActive = (library: Library, entry: ProfileEntry): boolean =>
  equalsIgnoreCase(entry.profile.id, library.active.profile.id);

export function summarise(library: Library, entry: ProfileEntry) {
  const { profile, shipped, modified } = entry;
  const { id, name, themeId, follow, groups } = profile;
  const widgetCount = groups.reduce((count, group) => count + group.widgets.length, 0);
  return { id, name, themeId, follow, widgetCount, shipped, modified, active: isActive(library, entry) };
}

const flatRef = ({ groupId, index, placement }: WidgetRef) => ({
  groupId,
  index,
  widget: placement.widget,
  options: placement.options,
});

export function visorLayout(profile: Profile): z.input<typeof layoutSchema> {
  return {
    bounds: visorBounds(),
    sections: sections.map(({ id, form, flow, overlayOnly }) => {
      const { placed, overflow, unsupported } = arrangeSection(id, profile.groups);
      return {
        id,
        form,
        flow,
        overlayOnly,
        rect: sectionRect(id),
        placed: placed.map((item) => ({ ...flatRef(item), form: item.form, rect: item.rect })),
        overflow: overflow.map(flatRef),
        unsupported: unsupported.map(flatRef),
      };
    }),
  };
}

/** Reads the profile again, so that the result is what is stored. */
export async function report(store: DocumentStore, profileId?: string) {
  const library = await readLibrary(store);
  const entry = findProfile(library, profileId);
  return { profile: summarise(library, entry), layout: visorLayout(entry.profile) };
}
