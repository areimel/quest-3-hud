import { limits } from "@quest3hud/schema/contract";
import { scanTitle } from "@quest3hud/schema/documents/scan";
import { Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { SheetHeader, SheetTitle } from "@/components/ui/sheet";
import { Textarea } from "@/components/ui/textarea";
import type { OpOutput } from "@quest3hud/core/ops/registry";
import { useMutation } from "../../data/ops";
import { useDraft } from "../../data/useDraft";
import { AiPanel } from "./AiPanel";
import { confidenceText, distanceText, savedDateTime } from "./catalogModel";
import { DeleteScans } from "./DeleteScans";
import { DescriptionFields } from "./DescriptionFields";
import { hasDescription } from "./entryModel";
import { ScanPicture } from "./ScanPicture";
import { TagInput } from "./TagInput";

export type ScanView = OpOutput<"catalog.get">["scan"];

interface Props {
  scan: ScanView;
  tagsInUse: string[];
  onDeleted(): void;
  onSettings(): void;
}

export function ScanEntry({ scan, tagsInUse, onDeleted, onSettings }: Props) {
  const update = useMutation("catalog.update");
  const remove = useMutation("catalog.delete");
  // Held here so that "Add to notes" and typing share one copy of the notes.
  const notes = useDraft(scan.notes, (value) => update.run({ id: scan.id, notes: value }));
  const title = scanTitle(scan);

  const facts = [
    ["Detected as", scan.label || "Unknown"],
    ["Confidence", confidenceText(scan.confidence)],
    ["Distance", distanceText(scan.distanceMetres)],
    ["Saved", savedDateTime(scan.savedUtcMs)],
  ];

  return (
    <>
      <SheetHeader className="pr-12">
        <SheetTitle className="break-words">{title}</SheetTitle>
      </SheetHeader>
      <div className="flex flex-col gap-5 px-4 pb-6">
        <ScanPicture
          id={scan.id}
          hasPicture={scan.hasPicture}
          version={scan.picture?.sha256 ?? scan.savedUtcMs}
          alt={title}
          className="aspect-4/3 max-h-96 w-full shrink-0 rounded-md object-contain"
        />
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
          {facts.map(([term, value]) => (
            <div key={term} className="contents">
              <dt className="text-muted-foreground">{term}</dt>
              <dd className="font-mono text-sm">{value}</dd>
            </div>
          ))}
        </dl>
        {!hasDescription(scan.description) && (
          <p className="text-sm text-live">No description yet. It may still be on its way from the headset.</p>
        )}
        <DescriptionFields id={scan.id} description={scan.description} />
        <div className="flex flex-col gap-1.5">
          <div className="flex items-baseline justify-between">
            <Label htmlFor="scan-notes">Notes</Label>
            <span className="font-mono text-xs text-muted-foreground">{notes.value.length}/{limits.scanNotesMaxLength}</span>
          </div>
          <Textarea id="scan-notes" rows={4} maxLength={limits.scanNotesMaxLength} value={notes.value} onChange={(e) => notes.set(e.target.value)} {...notes.bind} />
        </div>
        <TagInput id={scan.id} tags={scan.tags} inUse={tagsInUse} />
        <AiPanel
          onSettings={onSettings}
          scan={scan}
          notes={notes.value}
          onNotes={(value) => { notes.set(value); notes.flush(); }}
        />
        <DeleteScans what="this scan" onConfirm={async () => { if (await remove.run({ id: scan.id })) onDeleted(); }}>
          <Button variant="destructive" className="self-start" disabled={remove.pending}>
            <Trash2 aria-hidden="true" /> Delete scan
          </Button>
        </DeleteScans>
      </div>
    </>
  );
}
