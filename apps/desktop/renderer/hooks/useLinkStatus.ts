import { linkStatusOf, type LinkStatus } from "../data/linkModel";
import { useOpsStatus } from "../data/useService";

export type { LinkStatus };

/** The headset link, live. For the port, rejected documents and `problem`, read `useOp("link.status")`. */
export function useLinkStatus(): LinkStatus {
  return linkStatusOf(useOpsStatus().link);
}
