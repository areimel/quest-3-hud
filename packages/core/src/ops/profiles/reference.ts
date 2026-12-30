// What a palette or a model needs to edit a profile: widgets, themes and sections.
import {
  flowAxisSchema,
  sectionAnchorSchema,
  sectionIdSchema,
  sections,
  widgets,
} from "@quest3hud/schema/contract";
import { sectionRect, visorBounds, widgetForm } from "@quest3hud/schema/layout/sections";
import { shippedThemes } from "@quest3hud/schema/shipped";
import { z } from "zod";
import { readLists } from "../notes/book.ts";
import { defineOp, defineOps } from "../types.ts";
import { rectSchema } from "./view.ts";

const colour = z.string();

export const referenceOps = defineOps(
  defineOp({
    name: "profiles.listWidgets",
    summary: "List the widgets, the sections each can go in, their sizes and settable options.",
    input: z.object({}),
    output: z.object({
      widgets: z.array(
        z.object({
          id: z.string(),
          name: z.string(),
          forms: z.array(z.object({ form: z.string(), minWidth: z.number(), minHeight: z.number() })),
          sections: z.array(sectionIdSchema),
          options: z.array(
            z.object({
              key: z.string(),
              /** Display name, where the key reads badly. */
              name: z.string().optional(),
              /** Absent when any text is allowed. */
              values: z.array(z.string()).optional(),
              /** Display names by value. */
              labels: z.record(z.string(), z.string()).optional(),
              /** Whether the value is a comma-separated list of `values`. */
              multiple: z.boolean(),
              meaning: z.string(),
            }),
          ),
        }),
      ),
    }),
    mutates: false,
    destructive: false,
    async run(ctx) {
      const listNames = (await readLists(ctx.store)).map((list) => list.name);
      return {
        widgets: widgets.map(({ id, name, forms, minSizes, options }) => ({
          id,
          name,
          forms: forms.map((form) => ({
            form,
            minWidth: minSizes[form]!.width,
            minHeight: minSizes[form]!.height,
          })),
          sections: sections
            .filter((section) => !section.overlayOnly && widgetForm(id, section.id))
            .map((section) => section.id),
          // Options that stay on each side cannot be set from here.
          options: Object.entries(options)
            .filter(([, option]) => option.synced)
            .map(([key, { name, type, values, labels, meaning }]) => ({
              key,
              name,
              values: type === "noteListName" ? listNames : values,
              labels,
              multiple: type === "enumList",
              meaning,
            })),
        })),
      };
    },
  }),

  defineOp({
    name: "profiles.listThemes",
    summary: "List the HUD themes with their names and main colours.",
    input: z.object({}),
    output: z.object({
      themes: z.array(
        z.object({
          id: z.string(),
          name: z.string(),
          primary: colour,
          accent: colour,
          rail: colour,
          live: colour,
          alert: colour,
          text: colour,
          muted: colour,
          backplate: colour,
          font: z.string(),
        }),
      ),
    }),
    mutates: false,
    destructive: false,
    // Output validation drops the theme's other fields.
    run: () => ({ themes: shippedThemes() }),
  }),

  defineOp({
    name: "profiles.listSections",
    summary: "List the sections of the visor and their rectangles.",
    input: z.object({}),
    output: z.object({
      bounds: rectSchema,
      sections: z.array(
        z.object({
          id: sectionIdSchema,
          form: z.string(),
          flow: flowAxisSchema,
          anchor: sectionAnchorSchema,
          overlayOnly: z.boolean(),
          rect: rectSchema,
        }),
      ),
    }),
    mutates: false,
    destructive: false,
    run: () => ({
      bounds: visorBounds(),
      sections: sections.map(({ id, form, flow, anchor, overlayOnly }) => ({
        id,
        form,
        flow,
        anchor,
        overlayOnly,
        rect: sectionRect(id),
      })),
    }),
  }),
);
