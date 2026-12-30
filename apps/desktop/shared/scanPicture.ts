// The address of a scan's picture on the app's own protocol. Both sides use it: the page to build
// the URL, main to read the id back.
import { isSafeId } from "@quest3hud/schema/ids";
import { APP_ORIGIN } from "./csp";

const PREFIX = "/scan-picture/";

/** `version` only makes the address change when the picture does (its sha256, or the saved time). */
export function scanPictureUrl(scanId: string, version?: string | number): string {
  const query = version === undefined ? "" : `?v=${encodeURIComponent(version)}`;
  return `${APP_ORIGIN}${PREFIX}${isSafeId(scanId) ? scanId : "invalid"}${query}`;
}

export const isScanPicturePath = (pathname: string): boolean => pathname.startsWith(PREFIX);

/** The scan id in a URL path, or null unless the whole rest of the path is one usable id. */
export function scanIdFromPath(pathname: string): string | null {
  if (!isScanPicturePath(pathname)) return null;
  const id = pathname.slice(PREFIX.length);
  return isSafeId(id) ? id : null;
}
