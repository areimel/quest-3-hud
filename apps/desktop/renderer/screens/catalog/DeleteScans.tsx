import type { ReactNode } from "react";
import { ConfirmDialog } from "../../components/ConfirmDialog";

/** Asks before deleting; `children` is the button that opens it. */
export function DeleteScans({ what, onConfirm, children }: { what: string; onConfirm(): void; children: ReactNode }) {
  return (
    <ConfirmDialog
      trigger={children}
      title={<>Delete {what}?</>}
      description="The picture, description, notes and tags are removed from this computer and from the headset. This cannot be undone."
      confirmLabel="Delete"
      destructive
      onConfirm={onConfirm}
    />
  );
}
