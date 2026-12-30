// The open pairing offer. It holds the secret and the code, so it lives only in this state and
// goes when the view does.
import { useEffect, useRef, useState } from "react";
import type { OpOutput } from "@quest3hud/core/ops/registry";
import { invokeOp, useMutation } from "../../data/ops";

export type Offer = OpOutput<"pair.start">;

/** For leaving the screen: nothing is left to report a failure to, and the offer expires anyway. */
const abandon = () => void invokeOp("pair.cancel").catch(() => {});

export function usePairing() {
  const startOp = useMutation("pair.start");
  const cancelOp = useMutation("pair.cancel");
  const [offer, setOffer] = useState<Offer | null>(null);
  const open = useRef(false);
  const mounted = useRef(true);

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
      if (open.current) abandon();
    };
  }, []);

  return {
    offer,
    starting: startOp.pending,
    async start() {
      const next = await startOp.run();
      if (!next) return;
      if (!mounted.current) return abandon();
      open.current = true;
      setOffer(next);
    },
    async cancel() {
      // A failed cancel leaves the code live: keep showing it, so that it can be tried again.
      if ((await cancelOp.run()) === undefined) return;
      open.current = false;
      setOffer(null);
    },
    /** After success: the offer is used up, so there is nothing to cancel. */
    finish() {
      open.current = false;
      setOffer(null);
    },
  };
}

export type Pairing = ReturnType<typeof usePairing>;
