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
import { confirmation } from "../confirmation.ts";
import type { OpContext } from "../context.ts";
import { OpError } from "../errors.ts";
import { defineOp, defineOps } from "../types.ts";
import { delta, groupId, profileId, section, widgetIndex } from "./inputs.ts";
import { describeProfile, findProfile, readLibrary, saveProfile } from "./library.ts";
import { setOption } from "./options.ts";
import { report, reportSchema } from "./view.ts";

function accepted(result: EditResult): Profile {
  if (!result.ok) throw new OpError("refused", result.reason);
  return result.profile;
}

/** What a removal takes: words for the person, and the content itself. */
interface Loss {
  what: string;
  state: unknown;
}

/**
 * An operation that loads a profile, applies one edit and stores the result. One that `destroys`
 * something is destructive.
 */
function layoutOp<const N extends `profiles.${string}`, I extends z.ZodObject>(spec: {
  name: N;
  summary: string;
  input: I;
  edit(profile: Profile, input: z.output<I>, ctx: OpContext): EditResult | Promise<EditResult>;
  destroys?(profile: Profile, input: z.output<I>): Loss;
}) {
  async function edited(ctx: OpContext, input: z.output<I>) {
    const { profileId: wanted } = input as { profileId?: string };
    const { profile } = findProfile(await readLibrary(ctx.store), wanted);
    return { profile, next: accepted(await spec.edit(profile, input, ctx)) };
  }
  const { destroys } = spec;
  return defineOp({
    name: spec.name,
    summary: spec.summary,
    input: spec.input,
    output: reportSchema,
    mutates: true,
    destructive: destroys !== undefined,
    ...(destroys && {
      async confirm(ctx: OpContext, input: z.output<I>) {
        // The edit is tried first, so that one the editor would refuse is never asked about.
        const { profile } = await edited(ctx, input);
        const { what, state } = destroys(profile, input);
        return confirmation(
          `${what} of ${describeProfile(profile)}`,
          { ...input, profileId: profile.id },
          [profile.id, profile.name, state],
        );
      },
    }),
    async run(ctx, input) {
      const { profile, next } = await edited(ctx, input);
      await saveProfile(ctx.store, profile, next);
      return report(ctx.store, profile.id);
    },
  });
}

const widgetName = (id: string): string => findWidget(id)?.name ?? id;

/** A group that the editor has just accepted. */
const groupOf = (profile: Profile, id: string) => profile.groups.find((group) => group.id === id)!;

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
    input: z.object({ profileId, groupId, index: widgetIndex }),
    edit: (profile, input) => removeWidget(profile, input),
    destroys(profile, input) {
      const group = groupOf(profile, input.groupId);
      const placement = group.widgets[input.index]!;
      return {
        what: `the ${widgetName(placement.widget)} widget in ${group.section} (group ${group.id})`,
        state: [group.id, group.section, input.index, placement],
      };
    },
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
    summary: "Set an option of a placed widget: a notes widget's list, a timers widget's starting mode, or a resources widget's skin and readings.",
    input: z.object({
      profileId,
      groupId,
      index: widgetIndex,
      key: z.string().min(1).describe("The option's key, as profiles.listWidgets gives it"),
      value: z
        .string()
        .describe(
          "The new value; empty removes the option. An option marked multiple takes some of its values, comma-separated with no spaces, in the order to show them",
        ),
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
    input: z.object({ profileId, groupId }),
    edit: (profile, input) => removeGroup(profile, input),
    destroys(profile, input) {
      const group = groupOf(profile, input.groupId);
      const names = group.widgets.map((placement) => widgetName(placement.widget)).join(", ");
      return {
        what: `the group in ${group.section} with ${names} (group ${group.id})`,
        state: group,
      };
    },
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
