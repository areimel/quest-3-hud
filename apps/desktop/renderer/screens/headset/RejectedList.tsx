import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { useOp } from "../../data/ops";
import { documentName, rejectionReason, type LinkInfo } from "./headsetModel";

/** What the headset refused. Names are looked up only for the kinds that are listed. */
export function RejectedList({ rejected }: { rejected: LinkInfo["rejected"] }) {
  const has = (kind: string) => rejected.some(({ id }) => id.startsWith(`${kind}/`));
  const profiles = useOp("profiles.list", has("profile") ? {} : null);
  const lists = useOp("notes.lists", has("notes") ? {} : null);
  const scans = useOp("catalog.list", has("scan") ? {} : null);
  const names = { profiles: profiles.data?.profiles, lists: lists.data?.lists, scans: scans.data?.scans };

  return (
    <Card>
      <CardHeader><CardTitle role="heading" aria-level={2} className="font-display">Not accepted by the headset</CardTitle></CardHeader>
      <CardContent className="flex flex-col gap-3">
        <p className="text-muted-foreground">
          This PC keeps its copy, but the headset does not have these changes. Edit the item to send it again.
        </p>
        <ul className="flex flex-col divide-y">
          {rejected.map(({ id, code, message }) => (
            <li key={id} className="py-2">
              <p className="font-medium">{documentName(id, names)}</p>
              <p>{rejectionReason(code)}</p>
              <p className="font-mono text-xs break-all text-muted-foreground select-text">{id} · {message}</p>
            </li>
          ))}
        </ul>
      </CardContent>
    </Card>
  );
}
