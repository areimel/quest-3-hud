import { readFileSync, statSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";
import { mcpCommand } from "../../electron/features/mcpCommand";
import { brand } from "../../shared/brand";

const at = (file: string): string => resolve(__dirname, "../..", file);

describe("the hud launchers", () => {
  it("run the packaged executable as Node", () => {
    const script = readFileSync(at("build/linux/hud"), "utf8");
    expect(script).toContain(`ELECTRON_RUN_AS_NODE=1 exec "$here/../../${brand.packageName}"`);
  });
  it("/usr/bin/hud points into the install folder, named after the product", () => {
    expect(readFileSync(at("build/linux/usr-bin-hud"), "utf8")).toContain(`"/opt/${brand.name}/resources/cli/hud" "$@"`);
  });
  it("are executable", () => {
    for (const file of ["build/linux/hud", "build/linux/usr-bin-hud"]) expect(statSync(at(file)).mode & 0o111).toBe(0o111);
  });
});

describe("the MCP command", () => {
  const base = { resources: "/opt/x/resources", bundleDir: "/repo/apps/desktop/dist-electron", appImage: undefined };
  it("is the shipped launcher when packaged, the workspace one in development", () => {
    expect(mcpCommand({ ...base, packaged: true })).toEqual({ command: "/opt/x/resources/cli/hud", args: ["mcp"] });
    expect(mcpCommand({ ...base, packaged: false })?.command).toBe("/repo/packages/cli/bin/hud");
  });
  it("is nothing from an AppImage", () => {
    expect(mcpCommand({ ...base, packaged: true, appImage: "/a.AppImage" })).toBeNull();
  });
});
