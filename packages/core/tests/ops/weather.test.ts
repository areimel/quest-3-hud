import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import { describe, expect, it } from "vitest";
import { createRegistry } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";
import { timerOps } from "../../src/ops/timer.ts";
import { weatherOps } from "../../src/ops/weather.ts";

const registry = createRegistry([...timerOps, ...weatherOps]);

function context(fetch?: typeof globalThis.fetch) {
  return createTestContext({
    documents: Object.fromEntries(defaultDocuments().map(({ id, body }) => [id, body])),
    ...(fetch ? { overrides: { fetch } } : {}),
  });
}

const run = async (ctx: ReturnType<typeof context>, name: string, input?: unknown) =>
  (await registry.invoke(ctx, name, input)).output;

const leeds = { placeName: "Leeds, England", latitude: 53.8, longitude: -1.55 };

describe("weather place and unit", () => {
  it("sets, reads and clears the place", async () => {
    const ctx = context();
    const set = { ...leeds, hasLocation: true, unit: "Celsius" };
    expect(await run(ctx, "weather.setPlace", leeds)).toEqual(set);
    expect(await run(ctx, "weather.get")).toEqual(set);
    expect(await run(ctx, "weather.clearPlace")).toEqual({
      placeName: "",
      latitude: 0,
      longitude: 0,
      hasLocation: false,
      unit: "Celsius",
    });
    expect(ctx.changes).toHaveLength(2);
  });

  it("sets the unit", async () => {
    const ctx = context();
    expect(await run(ctx, "weather.setUnit", { unit: "Fahrenheit" })).toMatchObject({
      unit: "Fahrenheit",
    });
    expect(ctx.changes).toHaveLength(1);
  });

  it("commits nothing when nothing changes", async () => {
    const ctx = context();
    await run(ctx, "weather.get");
    await run(ctx, "weather.clearPlace");
    await run(ctx, "weather.setUnit", { unit: "Celsius" });
    expect(ctx.changes).toEqual([]);
  });

  it("rejects a bad place", async () => {
    const ctx = context();
    for (const bad of [{ placeName: " " }, { latitude: 91 }, { longitude: -181 }]) {
      await expect(run(ctx, "weather.setPlace", { ...leeds, ...bad })).rejects.toMatchObject({
        code: "invalid",
      });
    }
  });
});

describe("weather.searchPlaces", () => {
  it("sends only the search text and returns the places", async () => {
    const calls: [string, RequestInit | undefined][] = [];
    const ctx = context(async (url, init) => {
      calls.push([String(url), init]);
      return Response.json({
        results: [{ name: "Leeds", admin1: "England", latitude: 53.8, longitude: -1.55 }],
      });
    });
    expect(await run(ctx, "weather.searchPlaces", { query: "Leeds & co" })).toEqual({
      places: [leeds],
    });
    const [url, init] = calls[0]!;
    expect(url).toContain("name=Leeds+%26+co");
    expect(Object.keys(init ?? {})).toEqual(["signal"]);
    expect(ctx.changes).toEqual([]);
  });

  it.each([
    ["a network failure", () => Promise.reject(new TypeError("fetch failed"))],
    ["an HTTP error", async () => new Response("{}", { status: 500 })],
    ["a body that is not JSON", async () => new Response("<html>")],
    ["an unexpected shape", async () => Response.json({ results: "none" })],
  ])("reports %s as unavailable", async (_, fetch) => {
    await expect(run(context(fetch), "weather.searchPlaces", { query: "Leeds" })).rejects.toMatchObject(
      { code: "unavailable", message: expect.stringContaining("place search") },
    );
  });

  it("refuses an empty query", async () => {
    await expect(run(context(), "weather.searchPlaces", { query: "  " })).rejects.toMatchObject({
      code: "invalid",
    });
  });
});
