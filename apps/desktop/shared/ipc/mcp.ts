import { invoke } from "./define";

/** What a user puts in an MCP client's config. */
export interface McpCommand { command: string; args: string[] }

export const mcpIpc = {
  "mcp:command": invoke<[], McpCommand | null>(),   // null when there is no lasting `hud` to name (AppImage)
} as const;
