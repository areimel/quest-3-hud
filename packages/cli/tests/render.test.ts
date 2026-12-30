import { describe, expect, it } from "vitest";

import { render } from "../src/render.ts";

describe("render", () => {
  it("prints scalars as key: value", () => {
    expect(render({ ok: true, name: "Shop", place: null })).toBe("ok: true\nname: Shop\nplace: -\n");
  });

  it("prints arrays of objects as a table, with nested data under its row", () => {
    const groups = [
      { id: "g1", section: "Left", widgets: [{ widget: "clock" }] },
      { id: "g22", section: "TopRight", widgets: [] },
    ];
    expect(render({ groups })).toBe(
      [
        "groups:",
        "  #  id   section",
        "  0  g1   Left",
        "      widgets:",
        "        #  widget",
        "        0  clock",
        "  1  g22  TopRight",
        "      widgets: (none)",
        "",
      ].join("\n"),
    );
  });

  it("indents lists, objects and long text", () => {
    expect(render({ tags: ["a", "b"], size: { w: 1 }, notes: "one\ntwo", none: [] })).toBe(
      "tags:\n  - a\n  - b\nsize:\n  w: 1\nnotes:\n  one\n  two\nnone: (none)\n",
    );
  });

  it("drops terminal control characters", () => {
    expect(render({ text: "a\u001b[2Jb" })).toBe("text: a[2Jb\n");
  });
});
