import { Copy } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { copyText } from "./copyText";
import { SettingsCard } from "./SettingsCard";

const MCP_CONFIG = JSON.stringify({ mcpServers: { quest3hud: { command: "hud", args: ["mcp"] } } }, null, 2);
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

export function CliSection() {
  return (
    <SettingsCard title="Command line and agents">
      <p className="text-muted-foreground">
        Everything in this app is also available from the <code className="font-mono">hud</code> command and as MCP tools for AI agents.
      </p>
      <CopyBlock label="MCP client configuration" text={MCP_CONFIG} />
      <CopyBlock label="Example commands" text={EXAMPLES} />
    </SettingsCard>
  );
}
