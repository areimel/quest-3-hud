import { Button } from "@/components/ui/button";
import { Sheet, SheetContent, SheetHeader, SheetTitle } from "@/components/ui/sheet";
import { Skeleton } from "@/components/ui/skeleton";
import { useOp } from "../../data/ops";
import type { ScreenProps } from "../types";
import { ScanEntry } from "./ScanEntry";
import { useMissingPictures } from "./useMissingPictures";

interface Props {
  /** The open scan; null when closed. */
  id: string | null;
  tagsInUse: string[];
  navigate: ScreenProps["navigate"];
}

export function ScanSheet({ id, tagsInUse, navigate }: Props) {
  return (
    <Sheet open={id !== null} onOpenChange={(open) => { if (!open) navigate("catalog"); }}>
      <SheetContent
        aria-describedby={undefined}
        // Not into the first field: a focused field does not take incoming changes.
        onOpenAutoFocus={(e) => { e.preventDefault(); (e.currentTarget as HTMLElement).focus(); }}
        className="w-full gap-0 overflow-y-auto [-webkit-app-region:no-drag] sm:max-w-xl"
      >
        {id !== null && <Body key={id} id={id} tagsInUse={tagsInUse} navigate={navigate} />}
      </SheetContent>
    </Sheet>
  );
}

function Body({ id, tagsInUse, navigate }: Props & { id: string }) {
  const { data, error, refresh } = useOp("catalog.get", { id });
  const scan = data?.scan;
  useMissingPictures(scan && !scan.hasPicture ? scan.id : "", refresh);
  const gone = error?.code === "not_found";

  if (scan && !gone) return <ScanEntry scan={scan} tagsInUse={tagsInUse} onDeleted={() => navigate("catalog")} onSettings={() => navigate("settings")} />;
  return (
    <>
      <SheetHeader><SheetTitle>Scan</SheetTitle></SheetHeader>
      <div className="flex flex-col items-start gap-3 px-4">
        {error ? (
          <>
            <p role="alert">{error.message}</p>
            {!gone && <Button size="sm" variant="outline" onClick={refresh}>Retry</Button>}
          </>
        ) : (
          <>
            <Skeleton className="aspect-4/3 w-full" />
            <Skeleton className="h-24 w-full" />
          </>
        )}
      </div>
    </>
  );
}
