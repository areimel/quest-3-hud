import { CircleCheck, Maximize2 } from "lucide-react";
import { useEffect, useState, type ReactNode } from "react";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from "@/components/ui/dialog";
import { QrCode } from "../../components/QrCode";
import { useOp } from "../../data/ops";
import { formatCountdown, offerPhase } from "./headsetModel";
import { useNow } from "./useNow";
import type { Offer, Pairing } from "./usePairing";

const SUCCESS_MS = 4000;
const STEPS = ["In the headset, open Settings", "Choose Pairing, then Pair with PC", "Look at this code"];

interface Props {
  offer: Offer;
  pairing: Pairing;
  /** Troubleshooting, shown under the code until the headset has paired. */
  help: ReactNode;
}

export function PairingView({ offer, pairing, help }: Props) {
  const { data, refresh } = useOp("pair.status");
  const now = useNow(1000);
  const [seenExpiry, setSeenExpiry] = useState<number | null>(null);
  const phase = offerPhase(offer.expiresAtMs, data, now, seenExpiry === offer.expiresAtMs);
  const headsetName = data?.headset?.name;
  // Nothing announces the offer's changes. After success, one more look may be needed for the name.
  const poll = phase === "open" || phase === "locked" || (phase === "paired" && !headsetName);

  useEffect(() => {
    if (data?.expiresAtMs === offer.expiresAtMs) setSeenExpiry(offer.expiresAtMs);
  }, [data, offer.expiresAtMs]);

  useEffect(() => {
    if (!poll) return;
    refresh();
    const id = setInterval(refresh, 1000);
    return () => clearInterval(id);
  }, [poll, refresh]);

  if (phase === "paired") return <Paired name={headsetName ?? "Headset"} onDone={pairing.finish} />;

  if (phase === "expired" || phase === "ended") {
    return (
      <div className="flex flex-col gap-6">
        <div role="status" className="flex flex-col items-start gap-3 rounded-xl border p-6">
          <p>{phase === "expired" ? "This code has expired." : "This code is no longer open."}</p>
          <div className="flex gap-2">
            <Button onClick={() => void pairing.start()} disabled={pairing.starting} autoFocus>New code</Button>
            <Button variant="outline" onClick={() => void pairing.cancel()}>Cancel</Button>
          </div>
        </div>
        {help}
      </div>
    );
  }

  return (
    <div className="flex flex-wrap items-start gap-8">
      <div className="flex flex-col items-center gap-2">
        {/* White in both themes: the headset's camera reads it off the monitor. */}
        <div className="rounded-xl bg-white p-3"><QrCode text={offer.uri} size={460} /></div>
        <FullSize uri={offer.uri} />
      </div>
      <div className="flex max-w-md min-w-64 flex-1 flex-col gap-6">
        <ol className="flex flex-col gap-3">
          {STEPS.map((step, i) => (
            <li key={step} className="flex items-center gap-3 text-lg">
              <span aria-hidden="true" className="flex size-7 shrink-0 items-center justify-center rounded-full border border-primary font-mono text-sm">{i + 1}</span>
              {step}
            </li>
          ))}
        </ol>
        <section aria-labelledby="typed-heading" className="rounded-xl border p-4">
          <h2 id="typed-heading" className="font-medium">Camera cannot read it? Type these into the headset</h2>
          {phase === "locked" ? (
            <p role="status" className="mt-2 text-live">
              The typed code was entered wrongly too many times. The QR code still works, or cancel and pair again.
            </p>
          ) : (
            <dl className="mt-3 flex flex-col gap-3">
              <div>
                <dt className="text-xs text-muted-foreground">PC address{offer.addresses.length > 1 ? " (try the first)" : ""}</dt>
                {offer.addresses.map((address) => (
                  <dd key={address} className="font-mono text-2xl tracking-wider select-text">{address}</dd>
                ))}
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">Port</dt>
                <dd className="font-mono text-2xl tracking-wider select-text">{offer.port}</dd>
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">Code</dt>
                <dd className="font-mono text-3xl font-medium tracking-[0.2em] select-text">{offer.code}</dd>
              </div>
            </dl>
          )}
        </section>
        <div className="flex items-center justify-between gap-3">
          <p className="text-muted-foreground">
            Expires in <span role="timer" className="font-mono text-foreground">{formatCountdown(offer.expiresAtMs, now)}</span>
          </p>
          <Button variant="outline" onClick={() => void pairing.cancel()}>Cancel</Button>
        </div>
      </div>
      {help}
    </div>
  );
}

/** The code as large as the window allows, for a camera that struggles. */
function FullSize({ uri }: { uri: string }) {
  // Room for the dialog's own text and margins, and for the 44px title bar it must stay clear of.
  const size = Math.max(300, Math.min(window.innerWidth - 100, window.innerHeight - 220));
  return (
    <Dialog>
      <DialogTrigger asChild>
        <Button variant="ghost" size="sm"><Maximize2 aria-hidden="true" />Show larger</Button>
      </DialogTrigger>
      {/* `no-drag`: near the title bar its close button would otherwise move the window. */}
      <DialogContent className="flex max-h-[calc(100vh-6rem)] w-auto max-w-none flex-col items-center gap-2 overflow-auto p-4 [-webkit-app-region:no-drag] sm:max-w-none">
        <DialogTitle>Pairing code</DialogTitle>
        <DialogDescription>Look at this code with the headset. Press Escape to close.</DialogDescription>
        <div className="rounded-xl bg-white p-3"><QrCode text={uri} size={size} /></div>
      </DialogContent>
    </Dialog>
  );
}

function Paired({ name, onDone }: { name: string; onDone(): void }) {
  useEffect(() => {
    const id = setTimeout(onDone, SUCCESS_MS);
    return () => clearTimeout(id);
    // `onDone` is new on each render; the delay must not restart.
  }, []);
  return (
    <div role="status" className="flex flex-1 flex-col items-center justify-center gap-3 p-10 text-center">
      <CircleCheck aria-hidden="true" className="size-12 text-primary" strokeWidth={1.25} />
      <p className="text-xl">Paired with {name}</p>
      <Button onClick={onDone} autoFocus>Continue</Button>
    </div>
  );
}
