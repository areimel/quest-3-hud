import { CircleAlert, Glasses } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";
import { useOp } from "../../data/ops";
import { ConnectionNote } from "./ConnectionNote";
import { viewOfLink, type LinkInfo } from "./headsetModel";
import { PairedView } from "./PairedView";
import { PairingView } from "./PairingView";
import { RejectedList } from "./RejectedList";
import { usePairing } from "./usePairing";

export default function HeadsetScreen() {
  const { data, error, loading, refresh } = useOp("link.status");
  const pairing = usePairing();

  return (
    <Screen title="Headset" description="Pair your Quest 3 and watch the link.">
      {pairing.offer ? (
        <PairingView offer={pairing.offer} pairing={pairing} />
      ) : data ? (
        <Status link={data} pairing={pairing} />
      ) : loading ? (
        <div role="status" aria-label="Loading" className="flex flex-col gap-4">
          <Skeleton className="h-40" />
          <Skeleton className="h-56" />
        </div>
      ) : (
        <EmptyState icon={CircleAlert} message={error?.message ?? "The headset's status is not known."}>
          <Button variant="outline" onClick={refresh}>Try again</Button>
        </EmptyState>
      )}
    </Screen>
  );
}

function Status({ link, pairing }: { link: LinkInfo; pairing: ReturnType<typeof usePairing> }) {
  const view = viewOfLink(link);
  return (
    <div className="flex w-full max-w-3xl flex-col gap-4">
      {view.kind === "unpaired" ? (
        <div className="flex min-h-64 flex-col">
          <EmptyState icon={Glasses} message="Pairing links your headset to this PC. Profiles, notes and scans then stay in step both ways.">
            {view.problem && <p role="alert" className="text-live">{view.problem}</p>}
            <Button disabled={pairing.starting} onClick={() => void pairing.start()}>Pair headset</Button>
          </EmptyState>
        </div>
      ) : (
        <PairedView view={view} lastSyncMs={link.lastSyncMs} pairing={pairing} />
      )}
      {link.rejected.length > 0 && <RejectedList rejected={link.rejected} />}
      <ConnectionNote port={link.port} paired={view.kind === "paired"} />
    </div>
  );
}
