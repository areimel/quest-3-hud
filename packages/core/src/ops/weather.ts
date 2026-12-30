// Weather place, unit and place search (protocol 5.6).
import { limits, temperatureUnitSchema } from "@quest3hud/schema/contract";
import { cleanWeather, defaultWeather, weatherSchema } from "@quest3hud/schema/documents/weather";
import type { Weather } from "@quest3hud/schema/documents/weather";
import { WEATHER_DOC_ID } from "@quest3hud/schema/ids";
import { z } from "zod";
import { parsePlaces, placeSearchUrl } from "../weather/places.ts";
import type { OpContext } from "./context.ts";
import { OpError } from "./errors.ts";
import { defineOp, defineOps } from "./types.ts";

const SEARCH_TIMEOUT_MS = 15_000;

async function readWeather(ctx: OpContext): Promise<Weather> {
  return (await ctx.store.get<Weather>(WEATHER_DOC_ID))?.body ?? defaultWeather();
}

async function change(ctx: OpContext, changes: Partial<Weather>): Promise<Weather> {
  const current = await readWeather(ctx);
  const next = cleanWeather({ ...current, ...changes });
  // Writing untouched defaults would give them a revision that beats the headset's content.
  if (JSON.stringify(next) !== JSON.stringify(cleanWeather(current))) {
    await ctx.store.commit([{ id: WEATHER_DOC_ID, body: next }]);
  }
  return next;
}

/** The reply body, parsed from JSON. Sends nothing but the URL. */
async function fetchReply(ctx: OpContext, url: string): Promise<unknown> {
  let status: number;
  let text: string;
  try {
    const response = await ctx.fetch(url, { signal: AbortSignal.timeout(SEARCH_TIMEOUT_MS) });
    status = response.status;
    text = await response.text();
  } catch {
    throw new OpError("unavailable", "Could not reach the place search. Check the connection.");
  }
  if (status < 200 || status > 299) {
    throw new OpError("unavailable", `The place search failed (HTTP ${status}). Try again later.`);
  }
  try {
    return JSON.parse(text);
  } catch {
    return null;
  }
}

export const weatherOps = defineOps(
  defineOp({
    name: "weather.get",
    summary: "Read the place and temperature unit of the headset's weather.",
    input: z.object({}),
    output: weatherSchema,
    mutates: false,
    destructive: false,
    run: (ctx) => readWeather(ctx),
  }),

  defineOp({
    name: "weather.searchPlaces",
    summary: "Find places by name, to choose one for the weather.",
    input: z.object({
      query: z
        .string()
        .max(limits.placeNameMaxLength)
        .refine((text) => text.trim() !== "", "Give a place name to search for")
        .describe("A town or city name; only this text is sent to Open-Meteo"),
    }),
    output: z.object({
      places: z.array(
        z.object({ placeName: z.string(), latitude: z.number(), longitude: z.number() }),
      ),
    }),
    mutates: false,
    destructive: false,
    slow: true,
    async run(ctx, { query }) {
      const places = parsePlaces(await fetchReply(ctx, placeSearchUrl(query)));
      if (!places) {
        throw new OpError("unavailable", "The place search sent an unreadable reply.");
      }
      return { places };
    },
  }),

  defineOp({
    name: "weather.setPlace",
    summary: "Set the place the headset shows the weather for, from a place search result.",
    input: z.object({
      placeName: z
        .string()
        .max(limits.placeNameMaxLength)
        .refine((text) => text.trim() !== "", "Give the place a name")
        .describe("The name to show, as returned by weather.searchPlaces"),
      latitude: z.number().min(-90).max(90).describe("Degrees north, as returned by the search"),
      longitude: z.number().min(-180).max(180).describe("Degrees east, as returned by the search"),
    }),
    output: weatherSchema,
    mutates: true,
    destructive: false,
    run: (ctx, place) => change(ctx, { ...place, hasLocation: true }),
  }),

  defineOp({
    name: "weather.clearPlace",
    summary: "Forget the weather's place.",
    input: z.object({}),
    output: weatherSchema,
    mutates: true,
    destructive: false,
    run: (ctx) => change(ctx, { hasLocation: false }),
  }),

  defineOp({
    name: "weather.setUnit",
    summary: "Show temperatures in Celsius or Fahrenheit.",
    input: z.object({ unit: temperatureUnitSchema.describe("The temperature unit") }),
    output: weatherSchema,
    mutates: true,
    destructive: false,
    run: (ctx, { unit }) => change(ctx, { unit }),
  }),
);
