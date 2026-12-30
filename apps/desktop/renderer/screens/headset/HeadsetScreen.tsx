import { CircleAlert, Glasses } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "../../components/EmptyState";
import { LoadFailed } from "../../components/LoadFailed";
import { Screen } from "../../components/Screen";
import { useOp } from "../../data/ops";
import { useLinkStatus } from "../../hooks/useLinkStatus";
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
        <PairingView
          offer={pairing.offer}
          pairing={pairing}
          help={
            <div className="flex w-full max-w-3xl flex-col gap-4">
              {data?.problem && <p role="alert" className="text-live">{data.problem}</p>}
              <ConnectionNote port={pairing.offer.port} />
            </div>
          }
        />
      ) : data ? (
        <>
          {error && <LoadFailed variant="inline" message={error.message} retry={refresh} className="mb-4" />}
          <Status link={data} pairing={pairing} />
        </>
      ) : loading ? (
        <div role="status" aria-label="Loading" className="flex flex-col gap-4">
          <Skeleton className="h-40" />
          <Skeleton className="h-56" />
        </div>
      ) : (
        <LoadFailed icon={CircleAlert} message={error?.message ?? "The headset's status is not known."} retry={refresh} />
      )}
    </Screen>
  );
}

function Status({ link, pairing }: { link: LinkInfo; pairing: ReturnType<typeof usePairing> }) {
  const live = useLinkStatus();
  const view = viewOfLink(link, live);
  const lastSyncMs = "lastSyncMs" in live ? live.lastSyncMs : link.lastSyncMs;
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
        <PairedView view={view} lastSyncMs={lastSyncMs} pairing={pairing} />
      )}
      {link.rejected.length > 0 && <RejectedList rejected={link.rejected} />}
      <ConnectionNote port={link.port} portForm={{ paired: view.kind === "paired" }} />
    </div>
  );
}
