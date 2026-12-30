import { Copy } from "lucide-react";
import { useEffect, useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import type { McpCommand } from "../../../shared/ipc/mcp";
import { copyText } from "./copyText";
import { mcpConfig } from "./mcpConfig";
import { SettingsCard } from "../../components/SettingsCard";

const EXAMPLES = "hud notes lists\nhud profiles list --json";

function CopyBlock({ label, text }: { label: string; text: string }) {
  return (
    <div className="flex flex-col gap-1">
      <div className="flex items-center justify-between gap-2">
        <p className="font-medium">{label}</p>
        <Button size="sm" variant="ghost" aria-label={`Copy: ${label}`} onClick={() => {
          if (copyText(text)) toast.success("Copied");
          else toast.error("Could not copy. Select the text and copy it.");
        }}>
          <Copy aria-hidden="true" />Copy
        </Button>
      </div>
      <pre className="overflow-x-auto rounded-md bg-muted p-3 font-mono text-xs select-text">{text}</pre>
    </div>
  );
}

/** This installation's `hud mcp`, as an MCP client's config; nothing until main has answered. */
function McpConfig() {
  const [command, setCommand] = useState<McpCommand | null>();
  useEffect(() => {
    window.app.invoke("mcp:command").then(setCommand, (e: unknown) => console.warn("mcp:command failed:", e));
  }, []);
  if (command === undefined) return null;
  if (command === null) {
    return <p className="text-muted-foreground">The <code className="font-mono">hud</code> command comes with the .deb package.</p>;
  }
  return <CopyBlock label="MCP client configuration" text={mcpConfig(command)} />;
}

export function CliSection() {
  return (
    <SettingsCard title="Command line and agents">
      <p className="text-muted-foreground">
        Everything in this app is also available from the <code className="font-mono">hud</code> command and as MCP tools for AI agents.
      </p>
      <McpConfig />
      <CopyBlock label="Example commands" text={EXAMPLES} />
    </SettingsCard>
  );
}
