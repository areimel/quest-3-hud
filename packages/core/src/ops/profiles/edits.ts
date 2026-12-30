// Widgets and groups: each operation is one function of the headset's ProfileEditor port.
import type { Profile } from "@quest3hud/schema/documents/profile";
import {
  addWidget,
  canHold,
  canHoldGroup,
  mergeGroups,
  moveGroup,
  moveWidget,
  moveWidgetToSection,
  removeGroup,
  removeWidget,
  reorder,
  reorderWidget,
} from "@quest3hud/schema/layout/editor";
import type { EditResult } from "@quest3hud/schema/layout/editor";
import { findWidget } from "@quest3hud/schema/layout/sections";
import { z } from "zod";
import type { OpContext } from "../context.ts";
import { OpError } from "../errors.ts";
import { defineOp, defineOps } from "../types.ts";
import { delta, groupId, profileId, section, widgetIndex } from "./inputs.ts";
import { findProfile, readLibrary, saveProfile } from "./library.ts";
import { setOption } from "./options.ts";
import { report, reportSchema } from "./view.ts";

function accepted(result: EditResult): Profile {
  if (!result.ok) throw new OpError("refused", result.reason);
  return result.profile;
}

/** An operation that loads a profile, applies one edit and stores the result. */
function layoutOp<const N extends `profiles.${string}`, I extends z.ZodObject>(spec: {
  name: N;
  summary: string;
  destructive?: boolean;
  input: I;
  edit(profile: Profile, input: z.output<I>, ctx: OpContext): EditResult | Promise<EditResult>;
}) {
  return defineOp({
    name: spec.name,
    summary: spec.summary,
    input: spec.input,
    output: reportSchema,
    mutates: true,
    destructive: spec.destructive ?? false,
    async run(ctx, input) {
      const { profileId: wanted } = input as { profileId?: string };
      const { profile } = findProfile(await readLibrary(ctx.store), wanted);
      await saveProfile(ctx.store, profile, accepted(await spec.edit(profile, input, ctx)));
      return report(ctx.store, profile.id);
    },
  });
}

/** The contract's spelling of a widget id; an unknown one is left for the editor to refuse. */
const widgetId = (id: string): string => findWidget(id)?.id ?? id;

const widget = z.string().min(1).describe("A widget id, as profiles.listWidgets gives it");

export const layoutOps = defineOps(
  layoutOp({
    name: "profiles.addWidget",
    summary: "Add a widget to a section of a HUD profile, optionally setting its options.",
    input: z.object({
      profileId,
      section,
      widget,
      options: z
        .record(z.string(), z.string())
        .optional()
        .describe("Widget options by key, such as a notes list or a timer mode"),
    }),
    async edit(profile, input, ctx) {
      let result = addWidget(profile, { section: input.section, widgetId: widgetId(input.widget) });
      if (!result.ok) return result;
      // The widget is the last of the last group in the section.
      const group = result.profile.groups.findLast((item) => item.section === input.section)!;
      const place = { groupId: group.id, index: group.widgets.length - 1 };
      for (const [key, value] of Object.entries(input.options ?? {})) {
        result = await setOption(ctx.store, result.profile, { ...place, key, value });
        if (!result.ok) break;
      }
      return result;
    },
  }),

  layoutOp({
    name: "profiles.removeWidget",
    summary: "Remove one widget from a HUD profile.",
    destructive: true,
    input: z.object({ profileId, groupId, index: widgetIndex }),
    edit: (profile, input) => removeWidget(profile, input),
  }),

  layoutOp({
    name: "profiles.moveWidget",
    summary: "Move one widget into another group, or on its own into a section.",
    input: z
      .object({
        profileId,
        groupId,
        index: widgetIndex,
        toGroupId: z
          .string()
          .min(1)
          .optional()
          .describe("The group to join; give exactly one of toGroupId and toSection"),
        toSection: section
          .optional()
          .describe("The section to move to; give exactly one of toGroupId and toSection"),
      })
      .refine((input) => (input.toGroupId === undefined) !== (input.toSection === undefined), {
        message: "Give exactly one of toGroupId and toSection.",
      }),
    edit: (profile, { groupId, index, toGroupId, toSection }) =>
      toGroupId === undefined
        ? moveWidgetToSection(profile, { groupId, index, target: toSection! })
        : moveWidget(profile, { groupId, index, targetGroupId: toGroupId }),
  }),

  layoutOp({
    name: "profiles.reorderWidget",
    summary: "Move a widget earlier or later within its group.",
    input: z.object({ profileId, groupId, index: widgetIndex, delta }),
    edit: (profile, input) => reorderWidget(profile, input),
  }),

  layoutOp({
    name: "profiles.setWidgetOption",
    summary: "Set which list a notes widget shows, or the mode a timers widget starts in.",
    input: z.object({
      profileId,
      groupId,
      index: widgetIndex,
      key: z.string().min(1).describe("The option's key, as profiles.listWidgets gives it"),
      value: z.string().describe("The new value; empty removes the option"),
    }),
    edit: (profile, input, ctx) => setOption(ctx.store, profile, input),
  }),

  layoutOp({
    name: "profiles.moveGroup",
    summary: "Move a whole widget group to another section.",
    input: z.object({ profileId, groupId, section }),
    edit: (profile, input) =>
      moveGroup(profile, { groupId: input.groupId, target: input.section }),
  }),

  layoutOp({
    name: "profiles.reorderGroup",
    summary: "Move a group earlier or later among the groups of its section.",
    input: z.object({ profileId, groupId, delta }),
    edit: (profile, input) => reorder(profile, input),
  }),

  layoutOp({
    name: "profiles.mergeGroups",
    summary: "Join one widget group into another, so that they make one group.",
    input: z.object({
      profileId,
      sourceGroupId: groupId.describe("The group that is emptied and removed"),
      targetGroupId: groupId.describe("The group that takes its widgets"),
    }),
    edit: (profile, input) => mergeGroups(profile, input),
  }),

  layoutOp({
    name: "profiles.removeGroup",
    summary: "Remove a group and all its widgets from a HUD profile.",
    destructive: true,
    input: z.object({ profileId, groupId }),
    edit: (profile, input) => removeGroup(profile, input),
  }),

  defineOp({
    name: "profiles.checkFit",
    summary: "Check whether a widget or group would fit in a section, without changing anything.",
    input: z
      .object({
        profileId,
        section,
        widget: widget.optional().describe("A widget to add; give exactly one of widget and groupId"),
        groupId: groupId
          .optional()
          .describe("A group to move there; give exactly one of widget and groupId"),
      })
      .refine((input) => (input.widget === undefined) !== (input.groupId === undefined), {
        message: "Give exactly one of widget and groupId.",
      }),
    output: z.object({
      profileId: z.string(),
      section: z.string(),
      fits: z.boolean(),
      /** Why not; null when it fits. */
      reason: z.string().nullable(),
    }),
    mutates: false,
    destructive: false,
    async run(ctx, input) {
      const { profile } = findProfile(await readLibrary(ctx.store), input.profileId);
      const result =
        input.widget === undefined
          ? canHoldGroup(profile, input.section, input.groupId!)
          : canHold(profile, input.section, widgetId(input.widget));
      return {
        profileId: profile.id,
        section: input.section,
        fits: result.ok,
        reason: result.ok ? null : result.reason,
      };
    },
  }),
);
