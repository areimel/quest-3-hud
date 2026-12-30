// What the store itself requires of a document, for local edits and received ones alike.
import { SHIPPED_PROFILE_IDS, isShippedProfileId } from "@quest3hud/schema/contract";
import { profileDocId, sameDocumentId } from "@quest3hud/schema/ids";
import type { DocumentId } from "../ops/context.ts";
import type { Orm } from "./db.ts";
import { liveEntries } from "./documentRows.ts";

/** Protocol 5.1: a profile id may not differ from a shipped or stored one only in case. */
export async function clashesInCase(orm: Orm, id: string): Promise<boolean> {
  if (!id.startsWith("profile/")) return false;
  const taken = [
    ...SHIPPED_PROFILE_IDS.map(profileDocId),
    ...(await liveEntries(orm, "profile")).map((entry) => entry.id),
  ];
  return taken.some((other) => other !== id && sameDocumentId(other, id));
}

export function isShippedProfile(id: DocumentId): boolean {
  return id.startsWith("profile/") && isShippedProfileId(id.slice("profile/".length));
}
