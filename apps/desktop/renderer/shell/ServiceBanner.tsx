import { TriangleAlert } from "lucide-react";
import { Button } from "@/components/ui/button";
import { useService } from "../data/useService";

/** Across the top while the companion service cannot run: why, and a way to try again. */
export function ServiceBanner() {
  const { state, reason, retry } = useService();
  if (state !== "unavailable") return null;
  return (
    <div role="alert" className="flex items-center gap-3 border-b border-live/50 bg-live/10 px-4 py-2">
      <TriangleAlert aria-hidden="true" className="size-4 shrink-0 text-live" />
      <p className="min-w-0 flex-1">Service unavailable: {reason}</p>
      <Button size="sm" variant="outline" onClick={retry}>Try again</Button>
    </div>
  );
}
