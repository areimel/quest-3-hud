// The `hud mcp` command line of this installation. No electron import, so tests can run it.
import { join, resolve } from "node:path";
import type { McpCommand } from "../../shared/ipc/mcp";

export interface Installation {
  packaged: boolean;
  resources: string;                // process.resourcesPath
  bundleDir: string;                // dist-electron, used unpackaged
  appImage: string | undefined;     // $APPIMAGE
}

/** An AppImage is mounted at a new path each run and ships no lasting launcher. */
export function mcpCommand({ packaged, resources, bundleDir, appImage }: Installation): McpCommand | null {
  if (!packaged) return { command: resolve(bundleDir, "../../../packages/cli/bin/hud"), args: ["mcp"] };
  return appImage ? null : { command: join(resources, "cli", "hud"), args: ["mcp"] };
}
