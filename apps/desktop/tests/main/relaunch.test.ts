import { describe, expect, it } from "vitest";
import { createRelaunch } from "../../electron/relaunch";

describe("createRelaunch", () => {
  it("asks for nothing when no second instance arrived", () => {
    expect(createRelaunch().options(true, {})).toBeNull();
  });
  it("keeps the arguments of the last second instance, without the executable", () => {
    const r = createRelaunch();
    r.remember(["/opt/app/hud", "quest3hud://open/notes"]);
    r.remember(["/opt/app/hud", "--flag", "quest3hud://open/timer"]);
    expect(r.options(true, {})).toEqual({ args: ["--flag", "quest3hud://open/timer"] });
  });
  it("starts the AppImage itself, not the file inside its mount", () => {
    const r = createRelaunch();
    r.remember(["/tmp/.mount_x/hud"]);
    expect(r.options(true, { APPIMAGE: "/home/u/Hud.AppImage" })).toEqual({ args: [], execPath: "/home/u/Hud.AppImage" });
    expect(r.options(false, { APPIMAGE: "/home/u/Hud.AppImage" })).toEqual({ args: [] });
  });
});
