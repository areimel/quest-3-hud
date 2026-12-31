// Shared HUD preferences (protocol 5.6).
import { effectLevelSchema, isShippedProfileId, limits } from "@quest3hud/schema/contract";
import { cleanPrefs, defaultPrefs, prefsSchema } from "@quest3hud/schema/documents/prefs";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import { PREFS_DOC_ID, parseDocumentId } from "@quest3hud/schema/ids";
import { equalsIgnoreCase } from "@quest3hud/schema/text";
import { z } from "zod";
import type { DocumentStore } from "./context.ts";
import { OpError } from "./errors.ts";
import { defineOp, defineOps } from "./types.ts";

const { brightness, curveRadius } = limits.prefs;

async function readPrefs(store: DocumentStore): Promise<Prefs> {
  // Cleaned, so that a document stored before a preference existed reads with its default.
  return cleanPrefs((await store.get<Prefs>(PREFS_DOC_ID))?.body ?? defaultPrefs());
}

/** The id as it is stored, of a profile of the wearer's own or a shipped one. */
async function existingProfileId(store: DocumentStore, id: string): Promise<string> {
  const stored = (await store.list("profile"))
    .map((document) => parseDocumentId(document.id)?.key)
    .find((key) => typeof key === "string" && equalsIgnoreCase(key, id));
  if (stored) return stored;
  if (isShippedProfileId(id)) return id.toLowerCase();
  throw new OpError("not_found", `There is no profile with the id "${id}".`);
}

export const prefsOps = defineOps(
  defineOp({
    name: "prefs.get",
    summary: "Read the headset preferences shared by all profiles, including which is active.",
    input: z.object({}),
    output: prefsSchema,
    mutates: false,
    destructive: false,
    run: (ctx) => readPrefs(ctx.store),
  }),

  defineOp({
    name: "prefs.set",
    summary: "Change headset preferences such as brightness, clock format, sound or active profile.",
    input: z.object({
      activeProfileId: z.string().optional().describe("The id of the profile the headset shows"),
      use24Hour: z.boolean().optional().describe("Show the time on a 24-hour clock"),
      brightness: z
        .number()
        .optional()
        .describe(`HUD brightness, ${brightness.min} to ${brightness.max}`),
      effectsEnabled: z.boolean().optional().describe("Whether visual effects play"),
      soundEnabled: z.boolean().optional().describe("Whether sounds play"),
      brightRoom: z.boolean().optional().describe("Make the HUD easier to read in a bright room"),
      glow: effectLevelSchema.optional().describe("How much the HUD glows"),
      displayTexture: effectLevelSchema
        .optional()
        .describe("Scanlines, grain and colour fringing on the display"),
      glass: effectLevelSchema.optional().describe("The visor glass and helmet rim"),
      motes: effectLevelSchema.optional().describe("Drifting specks near the edge of the view"),
      curveRadius: z
        .number()
        .optional()
        .describe(`Radius of the visor's curve, ${curveRadius.min} to ${curveRadius.max}`),
    }),
    output: prefsSchema,
    mutates: true,
    destructive: false,
    async run(ctx, { activeProfileId, curveRadius: radius, ...topLevel }) {
      const current = await readPrefs(ctx.store);
      const given = Object.fromEntries(
        Object.entries(topLevel).filter(([, value]) => value !== undefined),
      );
      const next = cleanPrefs({
        ...current,
        ...given,
        ...(activeProfileId === undefined
          ? {}
          : { activeProfileId: await existingProfileId(ctx.store, activeProfileId) }),
        visor: { curveRadius: radius ?? current.visor.curveRadius },
      });
      // Writing untouched defaults would give them a revision that beats the headset's content.
      if (JSON.stringify(next) !== JSON.stringify(current)) {
        await ctx.store.commit([{ id: PREFS_DOC_ID, body: next }]);
      }
      return next;
    },
  }),
);
