import { cn } from "@/lib/utils";
import type { LinkStatus } from "../hooks/useLinkStatus";

function describe(status: LinkStatus): { label: string; dot: string } {
  switch (status.state) {
    case "unknown": return { label: "Headset status unknown", dot: "border border-muted-foreground" };
    case "connected": return { label: `${status.deviceName} connected`, dot: "bg-primary shadow-[0_0_8px_var(--primary)]" };
    case "offline": return { label: `${status.deviceName} offline`, dot: "bg-live" };
    case "unpaired": return { label: "No headset paired", dot: "border border-live" };
  }
}

export function StatusPill({ status, onClick }: { status: LinkStatus; onClick(): void }) {
  const { label, dot } = describe(status);
  return (
    <button type="button" onClick={onClick}
      className="flex w-full items-center gap-2 rounded-full border px-3 py-1.5 text-left font-mono text-xs hover:bg-sidebar-accent focus-visible:ring-2 focus-visible:ring-ring">
      <span aria-hidden="true" className={cn("size-2 shrink-0 rounded-full", dot)} />
      <span role="status" className="truncate">{label}</span>
    </button>
  );
}
