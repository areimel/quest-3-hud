import { useState, type FormEvent } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { useMutation } from "../../data/ops";
import { parsePort } from "./headsetModel";

/** Changed only on request, never while typing: it restarts the server and strands a paired headset. */
export function PortForm({ port, paired }: { port: number; paired: boolean }) {
  const setPort = useMutation("link.setPort");
  const [text, setText] = useState<string | null>(null); // null: showing the stored port
  const [asking, setAsking] = useState(false);
  const value = text ?? String(port);
  const next = parsePort(value);
  const changed = next !== null && next !== port;

  async function apply() {
    if (next !== null && (await setPort.run({ port: next }))) setText(null);
  }
  function submit(event: FormEvent) {
    event.preventDefault();
    if (!changed) return;
    if (paired) setAsking(true);
    else void apply();
  }

  return (
    <form onSubmit={submit} className="flex flex-col gap-2">
      <Label htmlFor="link-port">Port</Label>
      <div className="flex gap-2">
        <Input id="link-port" inputMode="numeric" className="w-28 font-mono" value={value}
          aria-invalid={next === null} aria-describedby="link-port-hint"
          onChange={(e) => setText(e.target.value)} />
        <Button type="submit" variant="outline" disabled={!changed || setPort.pending}>Change port</Button>
      </div>
      <p id="link-port-hint" className="text-xs text-muted-foreground">
        {next === null ? "Enter a number from 1 to 65535."
          : paired ? "The headset remembers the port. After a change you must pair it again."
          : "The headset connects to this port."}
      </p>
      <ConfirmDialog
        open={asking}
        onOpenChange={setAsking}
        title={<>Change the port to {next}?</>}
        description={<>The headset will keep trying port {port} and will not connect until you pair it again. Nothing is deleted on either side.</>}
        cancelLabel={`Keep port ${port}`}
        confirmLabel="Change port"
        onConfirm={() => void apply()}
      />
    </form>
  );
}
