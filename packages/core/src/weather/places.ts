// Open-Meteo place search, ported from the headset's WeatherApi. No network access here.
import { limits } from "@quest3hud/schema/contract";
import { flat } from "@quest3hud/schema/text";
import { z } from "zod";

const SEARCH_URL = "https://geocoding-api.open-meteo.com/v1/search";
const RESULT_COUNT = 5;

export interface Place {
  /** "Name, Region, Country" without empty parts, as the weather document holds it. */
  placeName: string;
  latitude: number;
  longitude: number;
}

export function placeSearchUrl(query: string): string {
  const parameters = new URLSearchParams({
    name: query.trim(),
    count: String(RESULT_COUNT),
    language: "en",
    format: "json",
  });
  return `${SEARCH_URL}?${parameters}`;
}

const part = z.string().catch("");

const resultSchema = z.object({
  name: z.string().trim().min(1),
  admin1: part,
  country: part,
  latitude: z.number().min(-90).max(90),
  longitude: z.number().min(-180).max(180),
});

// Open-Meteo leaves "results" out entirely when nothing matches.
const replySchema = z.object({
  error: z.literal(false).optional(),
  results: z.array(z.unknown()).nullish(),
});

/**
 * The places in a parsed reply, or null when it is not a search result (an error reply included).
 * An entry without a name or usable coordinates is left out.
 */
export function parsePlaces(reply: unknown): Place[] | null {
  const parsed = replySchema.safeParse(reply);
  if (!parsed.success) return null;
  return (parsed.data.results ?? []).flatMap((entry) => {
    const result = resultSchema.safeParse(entry);
    if (!result.success) return [];
    const { name, admin1, country, latitude, longitude } = result.data;
    const fullName = [name, admin1, country]
      .map((text) => text.trim())
      .filter(Boolean)
      .join(", ");
    return [{ placeName: flat(fullName, limits.placeNameMaxLength), latitude, longitude }];
  });
}
