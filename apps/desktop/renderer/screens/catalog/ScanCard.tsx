import { Check } from "lucide-react";
import { memo } from "react";
import { Badge } from "@/components/ui/badge";
import { cn } from "@/lib/utils";
import { savedDate, type ScanRow } from "./catalogModel";
import { ScanPicture } from "./ScanPicture";

interface Props {
  scan: ScanRow;
  selecting: boolean;
  selected: boolean;
  onPick(id: string): void;
}

export const ScanCard = memo(function ScanCard({ scan, selecting, selected, onPick }: Props) {
  return (
    <li className="[contain-intrinsic-size:auto_15rem] [content-visibility:auto]">
      <button
        type="button"
        onClick={() => onPick(scan.id)}
        aria-pressed={selecting ? selected : undefined}
        className={cn(
          "relative flex h-full w-full flex-col overflow-hidden rounded-lg border bg-card text-left outline-none hover:border-primary/60 focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50",
          selected && "border-primary ring-2 ring-primary",
        )}
      >
        <ScanPicture id={scan.id} hasPicture={scan.hasPicture} version={scan.savedUtcMs} alt={scan.title} className="aspect-4/3 w-full object-cover" />
        {selecting && (
          <span aria-hidden="true" className={cn("absolute top-2 left-2 flex size-5 items-center justify-center rounded border bg-background", selected && "bg-primary text-primary-foreground")}>
            {selected && <Check className="size-4" />}
          </span>
        )}
        <span className="flex flex-col gap-1 p-3">
          <span className="truncate font-medium">{scan.title}</span>
          <span className="truncate text-xs text-muted-foreground">
            {[scan.category, savedDate(scan.savedUtcMs)].filter(Boolean).join(" · ")}
          </span>
          {scan.tags.length > 0 && (
            <span className="flex flex-wrap gap-1">
              {scan.tags.map((tag) => <Badge key={tag} variant="secondary">{tag}</Badge>)}
            </span>
          )}
        </span>
      </button>
    </li>
  );
});
