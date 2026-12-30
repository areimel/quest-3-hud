/** The headset link as the UI shows it. */
export type LinkStatus =
  | { state: "unpaired" }
  | { state: "offline"; deviceName: string }
  | { state: "connected"; deviceName: string };

const UNPAIRED: LinkStatus = { state: "unpaired" };

/** Stub until the link service exists: the data layer replaces the body, not the signature. */
export function useLinkStatus(): LinkStatus {
  return UNPAIRED;
}
