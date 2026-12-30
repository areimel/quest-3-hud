import { Download } from "lucide-react";
import { useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { exportedText } from "./catalogModel";

/** Exports the given scans, or all of them (null). Main asks for the folder. */
export function ExportScans({ ids, label }: { ids: string[] | null; label: string }) {
  const [pending, setPending] = useState(false);

  async function run() {
    setPending(true);
    try {
      const reply = await window.app.invoke("catalog:export", ids);
      if (!reply.ok) toast.error(reply.error.message);
      else if (reply.output) toast.success(exportedText(reply.output), { description: reply.output.directory, duration: 10_000 });
    } catch {
      toast.error("Could not export the scans.");
    } finally {
      setPending(false);
    }
  }

  return (
    <Button variant="outline" disabled={pending || ids?.length === 0} onClick={() => void run()}>
      <Download aria-hidden="true" /> {label}
    </Button>
  );
}
