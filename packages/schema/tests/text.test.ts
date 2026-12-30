import { describe, expect, it } from "vitest";
import { contract } from "../src/contract.ts";
import { block, cleanTags, flat, joined, noteListId, slug, trim, truncate, uniqueNoteListName } from "../src/text.ts";

describe("contract case lists", () => {
  it.each(contract.noteListIds.cases)("list id of $name", ({ name, taken, id }) => {
    expect(noteListId(name, taken)).toBe(id);
  });

  it.each(contract.noteNameClash.cases)("name clash of $name", ({ name, taken, result }) => {
    expect(uniqueNoteListName(name, taken)).toBe(result);
  });

  it.each(contract.tagCases)("tags $in", ({ in: input, out }) => {
    expect(cleanTags(input)).toEqual(out);
    expect(cleanTags(cleanTags(input))).toEqual(out);
  });
});

describe("text rules", () => {
  it("trims C# white space, not JavaScript's", () => {
    expect(trim("\u0085 a \u3000")).toBe("a");
    expect(trim("\ufeffa")).toBe("\ufeffa");
  });

  it("joins lines", () => {
    expect(joined(" a \r\n\r\n b\u2028c\u0085 ", 80)).toBe("a b c");
    expect(joined(" \n ", 80)).toBe("");
  });

  it("flattens CR and LF only", () => {
    expect(flat(" a\r\nb\u2028c ", 80)).toBe("a  b\u2028c");
  });

  it("keeps line breaks in a block", () => {
    expect(block("\n a\r\nb\rc\u2029d \n", 80)).toBe("a\nb\nc\nd");
  });

  it("does not split a surrogate pair, and trims the cut end", () => {
    expect(truncate("ab\u{1F600}", 3)).toBe("ab");
    expect(truncate("ab cd", 3)).toBe("ab");
    expect(truncate("abc", 3)).toBe("abc");
  });

  it("lowercases as ToLowerInvariant does", () => {
    expect(slug("\u0130x", 32, "list")).toBe("ix");
  });
});
