// Every profile as the headset has it (protocol 5.3): the stored documents, and the shipped
// profiles that were never edited, which are not documents.
import { DEFAULT_PROFILE_ID, SHIPPED_PROFILE_IDS, limits } from "@quest3hud/schema/contract";
import { defaultPrefs } from "@quest3hud/schema/documents/prefs";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import { cleanProfile } from "@quest3hud/schema/documents/profile";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { PREFS_DOC_ID, newProfileId, profileDocId } from "@quest3hud/schema/ids";
import { shippedProfiles } from "@quest3hud/schema/shipped";
import { equalsIgnoreCase, flat } from "@quest3hud/schema/text";
import { isDeepStrictEqual } from "node:util";
import type { DocumentChange, DocumentId, DocumentStore } from "../context.ts";
import { OpError } from "../errors.ts";

export interface ProfileEntry {
  profile: Profile;
  /** One of the profiles the apps come with. */
  shipped: boolean;
  /** A shipped profile that no longer has its shipped arrangement. */
  modified: boolean;
}

export interface Library {
  /** The shipped profiles in shipped order, then the others as the headset sorts its files. */
  entries: ProfileEntry[];
  /** The one prefs names, or the first if this PC does not have that one. */
  active: ProfileEntry;
  prefs: Prefs;
}

const fileName = (profile: Profile): string => `${profile.id}.json`;

export async function readLibrary(store: DocumentStore): Promise<Library> {
  const stored = (await store.list<Profile>("profile")).map((document) => document.body);
  const prefs = (await store.get<Prefs>(PREFS_DOC_ID))?.body ?? defaultPrefs();
  const own = new Set(stored);
  const shipped = shippedProfiles().map((original): ProfileEntry => {
    const edited = stored.find((profile) => equalsIgnoreCase(profile.id, original.id));
    if (edited) own.delete(edited);
    const profile = edited ?? original;
    return { profile, shipped: true, modified: !isDeepStrictEqual(profile, original) };
  });
  const others = [...own]
    .sort((a, b) => (fileName(a) < fileName(b) ? -1 : 1))
    .map((profile): ProfileEntry => ({ profile, shipped: false, modified: false }));
  const entries = [...shipped, ...others];
  const named = (id: string) => entries.find((entry) => equalsIgnoreCase(entry.profile.id, id));
  const active = named(prefs.activeProfileId) ?? named(DEFAULT_PROFILE_ID)!;
  return { entries, active, prefs };
}

/** The profile with that id, else with that name, ignoring case; the active one if omitted. */
export function findProfile(library: Library, idOrName?: string): ProfileEntry {
  if (idOrName === undefined) return library.active;
  const byId = library.entries.find((entry) => equalsIgnoreCase(entry.profile.id, idOrName));
  if (byId) return byId;
  const name = flat(idOrName, limits.profileNameWireMaxLength);
  const byName = library.entries.filter((entry) => equalsIgnoreCase(entry.profile.name, name));
  if (byName.length > 1) {
    const ids = byName.map((entry) => entry.profile.id).join(", ");
    throw new OpError("invalid", `More than one profile is called "${name}"; use an id: ${ids}.`);
  }
  if (!byName[0]) throw new OpError("not_found", `There is no profile called "${idOrName}".`);
  return byName[0];
}

/** How a confirmation names a profile. */
export const describeProfile = (profile: Profile): string =>
  `the profile "${profile.name}" (${profile.id})`;

/** A typed profile name as it is stored; refuses a blank one. */
export function typedName(name: string): string {
  const cleaned = flat(name, limits.profile.nameTypedMaxLength);
  if (!cleaned) throw new OpError("refused", "A profile needs a name.");
  return cleaned;
}

export function freeProfileId(library: Library, name: string): string {
  const taken = [...SHIPPED_PROFILE_IDS, ...library.entries.map((entry) => entry.profile.id)];
  return newProfileId(name, taken);
}

const documentId = (id: string) => profileDocId(id) as DocumentId;

export function profileChange(profile: Profile): DocumentChange {
  return { id: documentId(profile.id), body: cleanProfile(profile) };
}

export function profileDeletion(id: string): DocumentChange {
  return { id: documentId(id), deleted: true };
}

export function activeChange(prefs: Prefs, activeProfileId: string): DocumentChange {
  return { id: PREFS_DOC_ID, body: { ...prefs, activeProfileId } };
}

/**
 * Stores an edited profile. An edit that changes nothing is not written, so that an untouched
 * shipped profile stays no document.
 */
export async function saveProfile(
  store: DocumentStore,
  current: Profile,
  next: Profile,
): Promise<void> {
  if (isDeepStrictEqual(cleanProfile(next), current)) return;
  await store.commit([profileChange(next)]);
}
