import { app } from "electron";
import { mcpCommand } from "../features/mcpCommand";
import { handle } from "./handle";
import { v } from "./validate";

export function register(): void {
  handle("mcp:command", v.none, () => mcpCommand({
    packaged: app.isPackaged, resources: process.resourcesPath, bundleDir: __dirname, appImage: process.env.APPIMAGE,
  }));
}
