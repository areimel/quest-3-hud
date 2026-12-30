import { describe, expect, it } from "vitest";
import { blocks, inline } from "../../../renderer/screens/assistant/safeText";

const text = (t: string) => ({ kind: "text", text: t });

describe("safe text", () => {
  it("splits inline code and leaves a lone backtick", () => {
    expect(inline("run `hud mcp` now")).toEqual([text("run "), { kind: "code", text: "hud mcp" }, text(" now")]);
    expect(inline("a ` b")).toEqual([text("a ` b")]);
  });
  it("keeps paragraphs, line breaks and lists", () => {
    expect(blocks("One\nTwo\n\n- a\n* b\n3. c\n4) d\nEnd")).toEqual([
      { kind: "paragraph", lines: [[text("One")], [text("Two")]] },
      { kind: "list", ordered: false, start: 1, items: [[text("a")], [text("b")]] },
      { kind: "list", ordered: true, start: 3, items: [[text("c")], [text("d")]] },
      { kind: "paragraph", lines: [[text("End")]] },
    ]);
  });
  it("keeps fenced code, closed or still streaming", () => {
    expect(blocks("```\n- x\n```\nafter")[0]).toEqual({ kind: "code", text: "- x" });
    expect(blocks("```js\nlet a")).toEqual([{ kind: "code", text: "let a" }]);
  });
  it("treats markup as plain text", () => {
    expect(blocks("<img src=x>")).toEqual([{ kind: "paragraph", lines: [[text("<img src=x>")]] }]);
  });
});
