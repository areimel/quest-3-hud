// What the store itself requires of a document, for local edits and received ones alike.
import { SHIPPED_PROFILE_IDS, isShippedProfileId } from "@quest3hud/schema/contract";
import { profileDocId, sameDocumentId } from "@quest3hud/schema/ids";
import type { DocumentId } from "../ops/context.ts";
import type { Orm } from "./db.ts";
import { allEntries, liveEntries, readEntry } from "./documentRows.ts";

/**
 * Protocol 5.1: a profile id may not differ from a shipped or stored one only in case. A
 * tombstone counts as stored for an id with no row of its own: the headset's ids ignore case,
 * so two spellings would leave one of them undeletable here.
 */
export async function clashesInCase(orm: Orm, id: string): Promise<boolean> {
  if (!id.startsWith("profile/")) return false;
  const differsInCase = (other: string) => other !== id && sameDocumentId(other, id);
  const live = [
    ...SHIPPED_PROFILE_IDS.map(profileDocId),
    ...(await liveEntries(orm, "profile")).map((entry) => entry.id),
  ];
  if (live.some(differsInCase)) return true;
  if (await readEntry(orm, id)) return false;
  return (await allEntries(orm)).some((entry) => differsInCase(entry.id));
}

export function isShippedProfile(id: DocumentId): boolean {
  return id.startsWith("profile/") && isShippedProfileId(id.slice("profile/".length));
}
