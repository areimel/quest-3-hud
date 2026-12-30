// The profiles that name a note list, which a rename must change with it (protocol 5.4).
import type { Profile } from "@quest3hud/schema/documents/profile";
import { cleanProfile } from "@quest3hud/schema/documents/profile";
import { shippedProfiles } from "@quest3hud/schema/shipped";
import { equalsIgnoreCase } from "@quest3hud/schema/text";
import type { DocumentChange, DocumentStore } from "../context.ts";
import { cleanListName } from "./book.ts";

/** Stored profiles, plus the shipped ones never edited, which are not documents. */
async function allProfiles(store: DocumentStore): Promise<Profile[]> {
  const stored = (await store.list<Profile>("profile")).map((document) => document.body);
  const untouched = shippedProfiles().filter(
    (shipped) => !stored.some((profile) => equalsIgnoreCase(profile.id, shipped.id)),
  );
  return [...stored, ...untouched];
}

/** The changes that point every notes widget naming `from` at `to`. */
export async function retargetProfiles(
  store: DocumentStore,
  from: string,
  to: string,
): Promise<DocumentChange[]> {
  return (await allProfiles(store)).flatMap((profile): DocumentChange[] => {
    let named = false;
    const retarget = <G extends Profile["groups"][number] | NonNullable<Profile["unplaced"]>[number]>(
      group: G,
    ): G => ({
      ...group,
      widgets: group.widgets.map((placement) => {
        const option = placement.options["list"];
        if (placement.widget !== "notes" || option === undefined) return placement;
        if (!equalsIgnoreCase(cleanListName(option), from)) return placement;
        named = true;
        return { ...placement, options: { ...placement.options, list: to } };
      }),
    });
    const body: Profile = {
      ...profile,
      groups: profile.groups.map(retarget),
      ...(profile.unplaced ? { unplaced: profile.unplaced.map(retarget) } : {}),
    };
    return named ? [{ id: `profile/${profile.id}`, body: cleanProfile(body) }] : [];
  });
}
