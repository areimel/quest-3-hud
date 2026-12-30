import { Button } from "@/components/ui/button";
import { useOp } from "../../data/ops";
import { AskPicture } from "./AskPicture";
import { DescribeAgain } from "./DescribeAgain";
import type { ScanView } from "./ScanEntry";

interface Props {
  scan: ScanView;
  notes: string;
  onNotes(value: string): void;
  onSettings(): void;
}

export function AiPanel({ scan, notes, onNotes, onSettings }: Props) {
  const { data, error } = useOp("ai.providers");
  // Both actions use the model for describing scans.
  const choice = data?.vision;
  const provider = data?.providers.find((p) => p.id === choice?.provider);
  const ready = provider && (provider.hasKey || !provider.needsKey) && (!provider.needsBaseUrl || provider.baseUrl);

  return (
    <section aria-labelledby="scan-ai" className="flex flex-col gap-3 border-t pt-4">
      <h3 id="scan-ai" className="font-semibold">Ask AI</h3>
      {error && !data ? <p role="alert" className="text-sm text-destructive">{error.message}</p>
        : !data ? null
        : !ready || !choice ? (
          <p className="text-sm text-muted-foreground">
            No AI provider is set up.{" "}
            <Button variant="link" className="h-auto p-0" onClick={onSettings}>Set one up in App settings</Button>
          </p>
        ) : !scan.hasPicture ? (
          <p className="text-sm text-muted-foreground">Available once the picture has arrived from the headset.</p>
        ) : (
          <>
            <p className="text-sm text-muted-foreground">
              These send this scan's picture to {provider.label} ({choice.model}).
            </p>
            <DescribeAgain id={scan.id} current={scan.description} />
            <AskPicture id={scan.id} notes={notes} onNotes={onNotes} />
          </>
        )}
    </section>
  );
}
