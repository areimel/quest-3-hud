import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { PLACEABLE_SECTION_IDS, profileSchema } from "../src/documents/profile.ts";
import { SECTION_IDS, SHIPPED_PROFILE_IDS, THEME_IDS, getWidget } from "../src/contract.ts";
import { shippedProfile, shippedProfiles, shippedTheme, shippedThemes } from "../src/shipped.ts";
import { OUTPUT_FILE, PROFILES_DIR, THEMES_DIR, readShippedFolder, renderShipped } from "../scripts/generate-shipped.ts";

const REGENERATE = "src/shipped.generated.ts is out of date with the shipped JSON. Run: pnpm exec tsx scripts/generate-shipped.ts";

describe("shipped.generated.ts", () => {
  it("is exactly what the generator writes from the headset's JSON", () => {
    const expected = renderShipped(readShippedFolder(PROFILES_DIR), readShippedFolder(THEMES_DIR));
    const checkedIn = readFileSync(OUTPUT_FILE, "utf8");
    expect(checkedIn, REGENERATE).toBe(expected);
  });
});

describe("shipped profiles and themes", () => {
  it("list the profile ids of the contract, in order", () => {
    expect(shippedProfiles().map((profile) => profile.id)).toEqual([...SHIPPED_PROFILE_IDS]);
  });

  it("list the theme ids of the contract, in order", () => {
    expect(shippedThemes().map((theme) => theme.id)).toEqual([...THEME_IDS]);
  });

  it.each(SHIPPED_PROFILE_IDS)("%s passes profileSchema and names only contract widgets, sections and themes", (id) => {
    const profile = shippedProfile(id);
    expect(profileSchema.safeParse(profile).success).toBe(true);
    expect(THEME_IDS).toContain(profile.themeId);
    for (const group of [...profile.groups, ...(profile.unplaced ?? [])]) {
      expect(SECTION_IDS).toContain(group.section);
      for (const { widget } of group.widgets) expect(getWidget(widget), `widget ${widget}`).toBeDefined();
    }
    for (const group of profile.groups) expect(PLACEABLE_SECTION_IDS).toContain(group.section);
  });

  it.each(THEME_IDS)("reads %s by id as the same theme as the list holds", (id) => {
    expect(shippedTheme(id)).toEqual(shippedThemes().find((theme) => theme.id === id));
  });
});
