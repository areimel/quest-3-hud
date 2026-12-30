import { limits } from "@quest3hud/schema/contract";
import { describe, expect, it } from "vitest";
import { parsePlaces, placeSearchUrl } from "../../src/weather/places.ts";

// Written by hand in the Open-Meteo geocoding shape.
export const reply = {
  results: [
    {
      id: 2644688,
      name: "Leeds",
      latitude: 53.79648,
      longitude: -1.54785,
      country: "United Kingdom",
      admin1: "England",
      timezone: "Europe/London",
    },
    { id: 1, name: "Leeds", latitude: 33.54818, longitude: -86.54443, admin1: "" },
  ],
  generationtime_ms: 0.5,
};

describe("placeSearchUrl", () => {
  it("encodes the trimmed query and asks for five English results", () => {
    const url = new URL(placeSearchUrl("  São Paulo & count=99# "));
    expect(url.origin + url.pathname).toBe("https://geocoding-api.open-meteo.com/v1/search");
    expect(Object.fromEntries(url.searchParams)).toEqual({
      name: "São Paulo & count=99#",
      count: "5",
      language: "en",
      format: "json",
    });
    expect(url.hash).toBe("");
  });
});

describe("parsePlaces", () => {
  it("joins name, region and country without empty parts", () => {
    expect(parsePlaces(reply)).toEqual([
      { placeName: "Leeds, England, United Kingdom", latitude: 53.79648, longitude: -1.54785 },
      { placeName: "Leeds", latitude: 33.54818, longitude: -86.54443 },
    ]);
  });

  it("reads a reply without results as no matches", () => {
    expect(parsePlaces({ generationtime_ms: 0.1 })).toEqual([]);
    expect(parsePlaces({ results: null })).toEqual([]);
  });

  it("leaves out entries without a name or usable coordinates", () => {
    const results = [
      null,
      { latitude: 1, longitude: 2 },
      { name: "  ", latitude: 1, longitude: 2 },
      { name: "A", latitude: "1", longitude: 2 },
      { name: "B", latitude: 91, longitude: 2 },
      { name: "C", latitude: 1, longitude: 2, admin1: 7 },
    ];
    expect(parsePlaces({ results })).toEqual([{ placeName: "C", latitude: 1, longitude: 2 }]);
  });

  it("cuts a long name to what the document accepts", () => {
    const places = parsePlaces({ results: [{ name: "x".repeat(300), latitude: 0, longitude: 0 }] });
    expect(places?.[0]?.placeName).toHaveLength(limits.placeNameMaxLength);
  });

  it.each([null, "text", [], { results: {} }, { error: true, reason: "bad" }])(
    "refuses %j",
    (bad) => expect(parsePlaces(bad)).toBeNull(),
  );
});
