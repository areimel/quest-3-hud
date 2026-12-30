import type { McpCommand } from "../../../shared/ipc/mcp";

/** The JSON to paste into an MCP client. The command is a file path, which may hold spaces or quotes. */
export function mcpConfig({ command, args }: McpCommand): string {
  return JSON.stringify({ mcpServers: { quest3hud: { command, args } } }, null, 2);
}
