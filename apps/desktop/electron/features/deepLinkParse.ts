import { brand } from "../../shared/brand";
import type { DeepLink } from "../../shared/ipc/app";

// quest3hud://open/<screen>[/<itemId>]
const SCREEN_ID = /^[a-z][a-z0-9-]{0,31}$/;
const ITEM_ID = /^[A-Za-z0-9_-]{1,64}$/;
const MAX_URL = 200;
const URL_SHAPE = /^([A-Za-z][A-Za-z0-9+.-]*):\/\/open((?:\/[^/?#\s]+){1,2})\/?$/i;

/** Strict: anything that is not exactly that form (query, fragment, extra segments, odd ids) is null. */
export function parseDeepLink(url: string): DeepLink | null {
  if (typeof url !== "string" || url.length > MAX_URL) return null;
  const m = URL_SHAPE.exec(url);
  if (!m || m[1].toLowerCase() !== brand.scheme) return null;
  const [screen, itemId] = m[2].split("/").slice(1);
  if (!SCREEN_ID.test(screen)) return null;
  if (itemId === undefined) return { screen };
  return ITEM_ID.test(itemId) ? { screen, itemId } : null;
}

/** The first deep link on a launch or second-instance command line. */
export function argvLink(argv: readonly string[]): DeepLink | null {
  for (const arg of argv.slice(1)) {
    if (arg === "--") break;
    const link = typeof arg === "string" ? parseDeepLink(arg) : null;
    if (link) return link;
  }
  return null;
}
