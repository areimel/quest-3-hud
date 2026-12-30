import type { LucideIcon } from "lucide-react";
import type { ReactNode } from "react";

const CORNERS = ["top-0 left-0 border-t border-l", "top-0 right-0 border-t border-r", "bottom-0 left-0 border-b border-l", "bottom-0 right-0 border-b border-r"];

/** Nothing to show yet: an icon and one line, framed like the headset's scan brackets. */
export function EmptyState({ icon: Icon, message, children }: { icon: LucideIcon; message: string; children?: ReactNode }) {
  return (
    <div className="relative flex flex-1 flex-col items-center justify-center gap-3 p-10 text-center">
      {CORNERS.map((c) => <span key={c} aria-hidden="true" className={`absolute size-5 border-primary/50 ${c}`} />)}
      <Icon aria-hidden="true" className="size-8 text-primary" strokeWidth={1.25} />
      <p className="max-w-md text-muted-foreground">{message}</p>
      {children}
    </div>
  );
}
