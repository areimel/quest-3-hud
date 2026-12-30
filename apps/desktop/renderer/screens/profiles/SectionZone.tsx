import { useDroppable } from "@dnd-kit/core";
import { editorReasons } from "@quest3hud/schema/contract";
import { cn } from "@/lib/utils";
import type { Box } from "./geometry";
import { sectionName } from "./names";
import type { DropTarget, LayoutSection } from "./types";
import type { DragState } from "./useDragDrop";

export function SectionZone({ section, box, drag }: { section: LayoutSection; box: Box; drag: DragState }) {
  const target: DropTarget = { kind: "section", section: section.id };
  const { setNodeRef } = useDroppable({ id: `section:${section.id}`, data: target });
  const fit = drag.source ? drag.fits[section.id] : undefined;
  const over = drag.source !== null && drag.over === section.id;
  const empty = section.placed.length === 0;

  return (
    <div
      ref={setNodeRef}
      style={box}
      role="group"
      aria-label={section.overlayOnly ? "Centre, kept clear" : `${sectionName(section.id)} section`}
      className={cn(
        "absolute flex items-center justify-center rounded-lg border border-dashed p-1 text-center",
        section.overlayOnly && "border-transparent bg-muted/40",
        fit?.fits && "border-signal bg-accent/40",
        fit && !fit.fits && "border-destructive/60 bg-destructive/5",
        over && "border-solid border-2",
      )}
    >
      {section.overlayOnly ? (
        <span className="text-xs text-muted-foreground">{drag.source ? editorReasons.KeptClear : "Kept clear"}</span>
      ) : (
        empty && <span className="text-xs text-muted-foreground">{sectionName(section.id)}</span>
      )}
    </div>
  );
}
