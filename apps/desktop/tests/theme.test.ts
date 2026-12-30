import { readFileSync, readdirSync, statSync } from "node:fs";
import { join, resolve } from "node:path";
import { describe, expect, it } from "vitest";
import { WINDOW_BG } from "../shared/settings";

const renderer = resolve(__dirname, "..", "renderer");
const css = readFileSync(join(renderer, "styles/theme.css"), "utf8");
const background = (selector: string): string | undefined =>
  css.match(new RegExp(`^${selector} \\{[^}]*?--background: (#[0-9A-Fa-f]{6});`, "m"))?.[1];

function* sources(dir: string): Generator<string> {
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) yield* sources(path);
    else if (/\.(tsx?|css)$/.test(name)) yield path;
  }
}

describe("palette", () => {
  it("main paints the same background as the stylesheet", () => {
    expect(background(":root")).toBe(WINDOW_BG.light);
    expect(background("\\.dark")).toBe(WINDOW_BG.dark);
  });
  it("raw hex colours appear only in the palette stylesheet (vendored shadcn components aside)", () => {
    const offenders = [...sources(renderer)].filter((f) =>
      !f.endsWith("theme.css") && !f.includes("/components/ui/") && /#[0-9a-fA-F]{6}\b|#[0-9a-fA-F]{3}\b/.test(readFileSync(f, "utf8")));
    expect(offenders).toEqual([]);
  });
});
