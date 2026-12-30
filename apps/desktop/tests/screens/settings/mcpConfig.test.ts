import { describe, expect, it } from "vitest";
import { mcpConfig } from "../../../renderer/screens/settings/mcpConfig";

describe("mcpConfig", () => {
  it("escapes a launcher path with spaces, quotes and backslashes", () => {
    const command = String.raw`/opt/Quest 3 "HUD"\Companion/resources/cli/hud`;
    expect(JSON.parse(mcpConfig({ command, args: ["mcp"] }))).toEqual({ mcpServers: { quest3hud: { command, args: ["mcp"] } } });
  });
});
