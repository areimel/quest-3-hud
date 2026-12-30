// The PC app's own settings, which are never synced to the headset, and file locations.
import { limits } from "@quest3hud/schema/contract";
import { flat } from "@quest3hud/schema/text";
import { z } from "zod";
import type { SettingsStore } from "./context.ts";
import { defineOp, defineOps } from "./types.ts";

/** Every general setting. Each is stored under its own key in `SettingsStore`. */
export const pcSettingsSchema = z.object({
  pcName: z
    .string()
    .max(limits.deviceNameMaxLength)
    .describe("The name the headset shows for this computer; empty for the computer's own name"),
  appearance: z
    .enum(["system", "light", "dark"])
    .describe("The desktop app's colours; system follows the computer"),
  startLinkAtLaunch: z
    .boolean()
    .describe("Whether the server the headset connects to starts with the app"),
});

export type PcSettings = z.output<typeof pcSettingsSchema>;

export const defaultPcSettings: Readonly<PcSettings> = {
  pcName: "",
  appearance: "system",
  startLinkAtLaunch: true,
};

const keys = pcSettingsSchema.keyof().options;

/** A missing or unusable stored value reads as the default. */
export async function readPcSettings(store: SettingsStore): Promise<PcSettings> {
  const entries = await Promise.all(
    keys.map(async (key) => {
      const stored = pcSettingsSchema.shape[key].safeParse(await store.get(key));
      return [key, stored.success ? stored.data : defaultPcSettings[key]] as const;
    }),
  );
  return Object.fromEntries(entries) as PcSettings;
}

const { pcName, appearance, startLinkAtLaunch } = pcSettingsSchema.shape;

export const settingsOps = defineOps(
  defineOp({
    name: "settings.get",
    summary: "Read this computer's own app settings, which are separate from the headset's.",
    input: z.object({}),
    output: pcSettingsSchema,
    mutates: false,
    destructive: false,
    run: (ctx) => readPcSettings(ctx.settings),
  }),

  defineOp({
    name: "settings.set",
    summary: "Change this computer's own app settings, such as its name or the app's appearance.",
    input: z.object({
      pcName: pcName.optional().describe(pcName.description ?? ""),
      appearance: appearance.optional().describe(appearance.description ?? ""),
      startLinkAtLaunch: startLinkAtLaunch.optional().describe(startLinkAtLaunch.description ?? ""),
    }),
    output: pcSettingsSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      for (const key of keys) {
        const value = input[key];
        if (value === undefined) continue;
        const isName = key === "pcName" && typeof value === "string";
        await ctx.settings.set(key, isName ? flat(value, limits.deviceNameMaxLength) : value);
      }
      return readPcSettings(ctx.settings);
    },
  }),

  defineOp({
    name: "settings.paths",
    summary: "Show where this computer keeps the app's data, log and service socket.",
    input: z.object({}),
    output: z.object({
      data: z.string().describe("The data folder"),
      log: z.string().describe("The log location"),
      socket: z.string().describe("The local service socket"),
    }),
    mutates: false,
    destructive: false,
    run: (ctx) => ({ ...ctx.paths }),
  }),
);
