// The registry of document kinds, and validation of an arriving body (protocol 5.2, 7.5).
import type { z } from "zod";
import { protocol } from "../contract.ts";
import type { DocumentKind, RejectCode } from "../contract.ts";
import { PREFS_DOC_ID, TIMER_DOC_ID, WEATHER_DOC_ID, noteListDocId, parseDocumentId } from "../ids.ts";
import { cleanNoteList, defaultNoteLists, noteListSchema } from "./notes.ts";
import type { NoteList } from "./notes.ts";
import { cleanPrefs, defaultPrefs, prefsSchema } from "./prefs.ts";
import type { Prefs } from "./prefs.ts";
import { cleanProfile, profileSchema } from "./profile.ts";
import type { Profile } from "./profile.ts";
import { cleanScan, scanSchema } from "./scan.ts";
import type { Scan } from "./scan.ts";
import { cleanTimer, defaultTimer, timerSchema } from "./timer.ts";
import type { Timer } from "./timer.ts";
import { cleanWeather, defaultWeather, weatherSchema } from "./weather.ts";
import type { Weather } from "./weather.ts";

export interface DocumentBodies {
  profile: Profile;
  notes: NoteList;
  timer: Timer;
  weather: Weather;
  prefs: Prefs;
  scan: Scan;
}

export type DocumentBody = DocumentBodies[DocumentKind];

export interface DocumentDefinition<Body> {
  schema: z.ZodType<Body>;
  /** For senders: applies the text rules and limits. Idempotent. */
  clean: (body: Body) => Body;
}

export const documentKinds: { [K in DocumentKind]: DocumentDefinition<DocumentBodies[K]> } = {
  profile: { schema: profileSchema, clean: cleanProfile },
  notes: { schema: noteListSchema, clean: (list) => cleanNoteList(list) },
  timer: { schema: timerSchema, clean: cleanTimer },
  weather: { schema: weatherSchema, clean: cleanWeather },
  prefs: { schema: prefsSchema, clean: cleanPrefs },
  scan: { schema: scanSchema, clean: cleanScan },
};

export function cleanBody<K extends DocumentKind>(kind: K, body: DocumentBodies[K]): DocumentBodies[K] {
  return documentKinds[kind].clean(body);
}

export type ParsedDocument =
  | { [K in DocumentKind]: { ok: true; kind: K; id: string; body: DocumentBodies[K] } }[DocumentKind]
  | { ok: false; code: RejectCode; message: string };

const rejected = (code: RejectCode, message: string): ParsedDocument => ({ ok: false, code, message });

/** A property that is null counts as absent. */
function withoutNulls(value: unknown): unknown {
  if (Array.isArray(value)) return value.map(withoutNulls);
  if (typeof value !== "object" || value === null) return value;
  return Object.fromEntries(
    Object.entries(value)
      .filter(([, item]) => item !== null)
      .map(([key, item]) => [key, withoutNulls(item)]),
  );
}

/** Says where and what without quoting the content, for `sync.reject`. */
function describeIssue(issue: z.core.$ZodIssue): { code: RejectCode; message: string } {
  // Keys under `options` are content, so the path stops there.
  const at = issue.path.indexOf("options");
  const path = (at < 0 ? issue.path : issue.path.slice(0, at + 1)).map(String).join(".") || "body";
  if (issue.code === "too_big" && issue.origin === "array") {
    return { code: "limit", message: `${path}: more than ${issue.maximum}` };
  }
  if (issue.code === "too_big" && issue.origin === "string") {
    return { code: "limit", message: `${path}: longer than ${issue.maximum}` };
  }
  const what = issue.code === "custom" ? issue.message : "missing, wrong type or out of range";
  return { code: "invalid", message: `${path}: ${what}` };
}

/**
 * Validates an arriving document. The returned body is normalised as the headset normalises
 * it on applying; store it with the revision as received. `conflict` and `storage-failed`
 * are the store's to decide.
 */
export function parseDocument(id: string, body: unknown): ParsedDocument {
  const parsedId = parseDocumentId(id);
  if (!parsedId) return rejected("unknown-kind", "unknown document id");
  // A body nested deeply enough to overflow the stack, or one with a cycle, is rejected and not thrown.
  let json: string | undefined;
  let withValues: unknown;
  try {
    json = JSON.stringify(body);
    withValues = withoutNulls(body);
  } catch {
    return rejected("invalid", "body: unreadable");
  }
  if (json === undefined) return rejected("invalid", "body: missing");
  if (new TextEncoder().encode(json).length > protocol.maxDocumentBytes) {
    return rejected("too-large", `body: more than ${protocol.maxDocumentBytes} bytes`);
  }
  const definition = documentKinds[parsedId.kind] as DocumentDefinition<DocumentBody>;
  const result = definition.schema.safeParse(withValues);
  if (!result.success) {
    const issues = result.error.issues.map(describeIssue);
    const first = issues.find((issue) => issue.code === "invalid") ?? issues[0];
    return rejected(first?.code ?? "invalid", first?.message ?? "body: invalid");
  }
  if (parsedId.key !== null && (result.data as { id: string }).id !== parsedId.key) {
    return rejected("id-mismatch", "id: differs from the document id");
  }
  return { ok: true, kind: parsedId.kind, id, body: definition.clean(result.data) } as ParsedDocument;
}

/**
 * The documents that exist before anything is edited, for the t = 0 rule (6.3). Shipped
 * profiles are not documents and scans have no default.
 */
export function defaultDocuments(): { id: string; body: DocumentBody }[] {
  return [
    ...defaultNoteLists().map((list) => ({ id: noteListDocId(list.id), body: list })),
    { id: TIMER_DOC_ID, body: defaultTimer() },
    { id: WEATHER_DOC_ID, body: defaultWeather() },
    { id: PREFS_DOC_ID, body: defaultPrefs() },
  ];
}
