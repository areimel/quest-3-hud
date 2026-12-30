import type { ScanDescription } from "@quest3hud/schema/documents/scan";
import { LoaderCircle } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { useMutation } from "../../data/ops";
import { compareDescriptions } from "./entryModel";

export function Working({ text }: { text: string }) {
  return (
    <p role="status" className="flex items-center gap-2 text-sm text-muted-foreground">
      <LoaderCircle aria-hidden="true" className="size-4 animate-spin motion-reduce:animate-none" />
      {text} This can take a minute; closing this panel discards the answer.
    </p>
  );
}

/** A new description, shown beside the current one; nothing is saved until Apply. */
export function DescribeAgain({ id, current }: { id: string; current: ScanDescription }) {
  const [proposed, setProposed] = useState<ScanDescription | null>(null);
  const describe = useMutation("ai.describeScan", { silent: true });
  const update = useMutation("catalog.update");
  const fields = proposed && compareDescriptions(current, proposed);

  async function start() {
    setProposed(null);
    const result = await describe.run({ scanId: id, save: false });
    if (result) setProposed(result.description);
  }

  async function apply() {
    if (proposed && (await update.run({ id, ...proposed }))) setProposed(null);
  }

  return (
    <div className="flex flex-col gap-2">
      <Button variant="outline" className="self-start" disabled={describe.pending} onClick={start}>Describe again</Button>
      {describe.pending && <Working text="Describing the picture." />}
      {describe.error && <p role="alert" className="text-sm text-destructive">{describe.error.message}</p>}
      {fields && (
        <div className="flex flex-col gap-3 rounded-md border p-3">
          {fields.every((f) => !f.changed) && <p role="status" className="text-sm">The new description is the same as the current one.</p>}
          {fields.filter((f) => f.changed).map((f) => (
            <div key={f.key}>
              <h4 className="font-medium">{f.label}</h4>
              <div className="mt-1 grid grid-cols-2 gap-3 text-sm break-words whitespace-pre-line">
                <div>
                  <span className="text-xs text-muted-foreground">Current</span>
                  <p>{f.current || "Empty"}</p>
                </div>
                <div>
                  <span className="text-xs text-signal">Proposed</span>
                  <p>{f.proposed || "Empty"}</p>
                </div>
              </div>
            </div>
          ))}
          <div className="flex gap-2">
            {fields.some((f) => f.changed) && <Button size="sm" disabled={update.pending} onClick={apply}>Apply</Button>}
            <Button size="sm" variant="outline" onClick={() => setProposed(null)}>Discard</Button>
          </div>
        </div>
      )}
    </div>
  );
}
