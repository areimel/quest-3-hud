// The headset's receive rules (protocol 5.2 to 5.7, 6.4 and 7.4).
import { DOCUMENT_KINDS, isShippedProfileId, limits, protocol } from "@quest3hud/schema/contract";
import type { RejectCode } from "@quest3hud/schema/contract";
import { parseDocument } from "@quest3hud/schema/documents/kinds";
import type { DocumentBody } from "@quest3hud/schema/documents/kinds";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import { SCAN_EDITABLE_FIELDS } from "@quest3hud/schema/documents/scan";
import type { Scan } from "@quest3hud/schema/documents/scan";
import { PREFS_DOC_ID, compareApplyOrder, isDeletableKind, parseDocumentId, scanDocId } from "@quest3hud/schema/ids";
import type { SyncDocEntry } from "@quest3hud/schema/link/messages";
import { classifyIncoming, kindOf } from "@quest3hud/schema/link/revisions";
import type { Revision } from "@quest3hud/schema/link/revisions";
import { equalsIgnoreCase, joined, uniqueNoteListName } from "@quest3hud/schema/text";

import type { HeadsetState } from "./state.ts";

export interface Rejection {
  id: string;
  rev: Revision;
  code: RejectCode;
  message: string;
}

export interface ReceiveResult {
  applied: string[];
  rejected: Rejection[];
  /** Documents the headset changed in answer, to be sent back. */
  corrections: string[];
}

/** Scan ids whose picture the headset should hold and does not. */
export function missingPictures(state: HeadsetState): string[] {
  return state
    .liveOfKind("scan")
    .map((d) => d.body as Scan)
    .filter((scan) => scan.picture && !state.pictures.has(scan.id))
    .map((scan) => scan.id);
}

/** Removes the oldest scans over the cap (5.7); returns their document ids. */
export function evictScans(state: HeadsetState): string[] {
  const scans = state.liveOfKind("scan").map((d) => d.body as Scan);
  const excess = scans.length - limits.scanCatalog.maxEntries;
  if (excess <= 0) return [];
  const oldest = scans.sort((a, b) => a.savedUtcMs - b.savedUtcMs).slice(0, excess);
  return oldest.map((scan) => scanDocId(scan.id)).filter((id) => state.remove(id));
}

const KNOWN_KINDS: readonly string[] = DOCUMENT_KINDS;

type Outcome = { reject: [RejectCode, string] } | { applied: boolean; correction?: boolean };

function applyDelete(state: HeadsetState, doc: SyncDocEntry): Outcome {
  const kind = parseDocumentId(doc.id)!.kind;
  if (!isDeletableKind(kind)) return { reject: ["invalid", "this document cannot be deleted"] };
  const local = state.get(doc.id);
  const decision = classifyIncoming(local, { id: doc.id, rev: doc.rev, deleted: true }, state.linkNow());
  if (decision === "invalid") return { reject: ["invalid", "rev: not usable"] };
  if (decision === "ignore") return { applied: false };
  // A refused delete (6.4): keep the copy under a newer revision and send it.
  const refused =
    local !== undefined &&
    !local.deleted &&
    ((kind === "profile" && isShippedProfileId(parseDocumentId(doc.id)!.key!)) ||
      (kind === "notes" && state.noteLists().length <= 1));
  if (refused) {
    state.restamp(local.id, doc.rev, local.body!);
    return { applied: false, correction: true };
  }
  state.accept(doc.id, doc.rev, undefined);
  return { applied: true };
}

/** A clashing name gets a number, a blank one keeps the present name (5.4). */
function repairList(state: HeadsetState, incoming: NoteList, rawName: string) {
  const lists = state.noteLists();
  const own = lists.find((list) => equalsIgnoreCase(list.id, incoming.id));
  const blank = joined(rawName, limits.notes.maxNameLength) === "";
  const wanted = blank ? (own?.name ?? limits.notes.fallbackListName) : incoming.name;
  const others = lists.filter((list) => list !== own).map((list) => list.name);
  const name = uniqueNoteListName(wanted, others);
  return { list: { ...incoming, name }, clashed: name !== wanted };
}

function applyUpsert(state: HeadsetState, doc: SyncDocEntry): Outcome {
  const parsed = parseDocument(doc.id, doc.body);
  if (!parsed.ok) return { reject: [parsed.code, parsed.message] };
  if (parsed.kind === "profile") {
    const clash = state
      .profileIds()
      .concat(state.entries().flatMap((d) => (d.id.startsWith("profile/") ? [d.id.slice(8)] : [])))
      .some((id) => id !== parsed.body.id && equalsIgnoreCase(id, parsed.body.id));
    if (clash) return { reject: ["conflict", "id: differs from a stored one only in case"] };
  }
  const local = state.get(doc.id);
  const decision = classifyIncoming(local, { id: doc.id, rev: doc.rev, deleted: false }, state.linkNow());
  if (decision === "invalid") return { reject: ["invalid", "rev: not usable"] };
  if (decision === "ignore") return { applied: false };

  let body: DocumentBody = state.localBody(doc.id, parsed.body);
  let correction = false;
  if (parsed.kind === "notes") {
    const repaired = repairList(state, parsed.body, (doc.body as NoteList).name);
    body = repaired.list;
    correction = repaired.clashed;
  } else if (parsed.kind === "scan" && local && !local.deleted) {
    const editable = Object.fromEntries(SCAN_EDITABLE_FIELDS.map((field) => [field, parsed.body[field]]));
    body = { ...(local.body as Scan), ...editable };
  } else if (parsed.kind === "prefs") {
    const known = state.profileIds().includes(parsed.body.activeProfileId);
    if (!known) {
      body = { ...parsed.body, activeProfileId: (local!.body as Prefs).activeProfileId };
      correction = true;
    }
  }
  if (correction) state.restamp(doc.id, doc.rev, body);
  else state.accept(doc.id, doc.rev, body);
  return { applied: true, correction };
}

function applyOne(state: HeadsetState, doc: SyncDocEntry, docKinds: readonly string[] | undefined): Outcome {
  // Before the body is looked at (12.2).
  if (docKinds && !docKinds.includes(kindOf(doc.id))) return { reject: ["unknown-kind", "not served on this link"] };
  if (!parseDocumentId(doc.id)) {
    return { reject: [KNOWN_KINDS.includes(kindOf(doc.id)) ? "invalid" : "unknown-kind", "unusable document id"] };
  }
  return doc.deleted ? applyDelete(state, doc) : applyUpsert(state, doc);
}

/** One `sync.docs` message. A bad document does not stop the rest. */
export function applyIncoming(
  state: HeadsetState,
  docs: readonly SyncDocEntry[],
  docKinds?: readonly string[],
): ReceiveResult {
  const result: ReceiveResult = { applied: [], rejected: [], corrections: [] };
  for (const doc of [...docs].sort(compareApplyOrder)) {
    const outcome = applyOne(state, doc, docKinds);
    if ("reject" in outcome) {
      const [code, message] = outcome.reject;
      result.rejected.push({ id: doc.id, rev: doc.rev, code, message: message.slice(0, protocol.maxRejectMessageLength) });
      continue;
    }
    if (outcome.applied) result.applied.push(doc.id);
    if (outcome.correction) result.corrections.push(doc.id);
  }
  // The active profile may have been deleted without `prefs` naming another.
  const prefs = state.prefs;
  const ids = state.profileIds();
  if (!ids.includes(prefs.activeProfileId) && state.commit(PREFS_DOC_ID, { ...prefs, activeProfileId: ids[0]! })) {
    result.corrections.push(PREFS_DOC_ID);
  }
  result.corrections.push(...evictScans(state));
  result.corrections = [...new Set(result.corrections)];
  return result;
}
