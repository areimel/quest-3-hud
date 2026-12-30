import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { cn } from "@/lib/utils";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { useMutation } from "../../data/ops";
import { relativeTime, type LinkInfo, type LinkView } from "./headsetModel";
import { useNow } from "./useNow";
import type { Pairing } from "./usePairing";

interface Props {
  view: Extract<LinkView, { kind: "paired" }>;
  lastSyncMs: LinkInfo["lastSyncMs"];
  pairing: Pairing;
}

export function PairedView({ view, lastSyncMs, pairing }: Props) {
  const now = useNow(5000);
  const disconnect = useMutation("link.disconnect");
  const forget = useMutation("pair.forget");
  const { name, connected, reason } = view;

  return (
    <Card>
      <CardContent className="flex flex-col gap-4">
        <div>
          <h2 className="font-display text-xl font-semibold">{name}</h2>
          <p role="status" className="mt-1 flex items-center gap-2">
            <span aria-hidden="true" className={cn("size-2 rounded-full", connected ? "bg-primary" : "bg-live")} />
            {connected ? "Connected" : "Offline"}
          </p>
          {reason && <p className="mt-1 text-live">{reason}</p>}
          <p className="mt-1 text-muted-foreground">
            Last sync: {lastSyncMs === null ? "none since the app started" : relativeTime(lastSyncMs, now)}
          </p>
          {!connected && <p className="text-muted-foreground">You can keep editing. Changes sync when it connects.</p>}
        </div>
        <div className="flex flex-wrap gap-2">
          {connected && (
            <Button variant="outline" disabled={disconnect.pending} onClick={() => void disconnect.run()}
              title="Closes the link now. The headset may connect again.">
              Disconnect
            </Button>
          )}
          <Button variant="outline" disabled={pairing.starting} onClick={() => void pairing.start()}>Pair again</Button>
          <ConfirmDialog
            trigger={<Button variant="destructive" className="ml-auto" disabled={forget.pending}>Forget headset</Button>}
            title={<>Forget {name}?</>}
            description="The headset will need pairing again before it can sync. This PC keeps its copy of your profiles, notes and scans."
            confirmLabel="Forget headset"
            destructive
            pending={forget.pending}
            onConfirm={() => void forget.run()}
          />
        </div>
      </CardContent>
    </Card>
  );
}
