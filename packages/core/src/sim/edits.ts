// What a wearer does on the headset. Each function returns the ids of the documents it changed,
// which the caller sends together; an empty list means nothing changed or the edit was refused.
import { isShippedProfileId, limits } from "@quest3hud/schema/contract";
import type { DocumentBody } from "@quest3hud/schema/documents/kinds";
import { cleanNoteList } from "@quest3hud/schema/documents/notes";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import { cleanPrefs } from "@quest3hud/schema/documents/prefs";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import { cleanProfile } from "@quest3hud/schema/documents/profile";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { cleanScan, emptyScanDescription } from "@quest3hud/schema/documents/scan";
import type { Scan, ScanDescription } from "@quest3hud/schema/documents/scan";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { cleanWeather } from "@quest3hud/schema/documents/weather";
import type { Weather } from "@quest3hud/schema/documents/weather";
import { PREFS_DOC_ID, TIMER_DOC_ID, WEATHER_DOC_ID, noteListDocId, profileDocId, scanDocId } from "@quest3hud/schema/ids";
import * as engine from "@quest3hud/schema/timer/engine";
import { equalsIgnoreCase, joined } from "@quest3hud/schema/text";
import { sha256 } from "@quest3hud/schema/link/crypto";

import { evictScans } from "./receive.ts";
import type { HeadsetState } from "./state.ts";

export interface NewScan {
  label: string;
  jpeg?: Uint8Array | undefined;
  id?: string | undefined;
  savedUtcMs?: number | undefined;
  confidence?: number | undefined;
  distanceMetres?: number | undefined;
  description?: ScanDescription | undefined;
  notes?: string | undefined;
  tags?: string[] | undefined;
}

const committed = (state: HeadsetState, id: string, body: DocumentBody, automatic = false): string[] =>
  state.commit(id, body, automatic) ? [id] : [];

export function editNote(state: HeadsetState, listId: string, mutate: (list: NoteList) => void): string[] {
  const id = noteListDocId(listId);
  const current = state.body<NoteList>(id);
  if (!current) return [];
  const next = structuredClone(current);
  mutate(next);
  return committed(state, id, cleanNoteList({ ...next, id: current.id }, current.name));
}

export function addNoteLine(state: HeadsetState, listId: string, text: string, isCheckbox: boolean): string[] {
  return editNote(state, listId, (list) => {
    if (list.lines.length < limits.notes.maxLinesPerList) list.lines.push({ text, isCheckbox, done: false });
  });
}

/** Toggles a checkbox line, or sets it. */
export function tickLine(state: HeadsetState, listId: string, index: number, done?: boolean): string[] {
  return editNote(state, listId, (list) => {
    const line = list.lines[index];
    if (line?.isCheckbox) line.done = done ?? !line.done;
  });
}

/** Refused for a blank or taken name. Profiles naming the list follow it, in the same message (5.4). */
export function renameList(state: HeadsetState, listId: string, name: string): string[] {
  const list = state.body<NoteList>(noteListDocId(listId));
  const clean = joined(name, limits.notes.maxNameLength);
  if (!list || !clean) return [];
  if (state.noteLists().some((other) => other !== list && equalsIgnoreCase(other.name, clean))) return [];
  const names = (option: string) => {
    const lists = state.noteLists();
    const byName = lists.find((other) => equalsIgnoreCase(other.name, option));
    return (byName ?? lists.find((other) => equalsIgnoreCase(other.id, option))) === list;
  };
  const profiles = state.profileIds().flatMap((profileId) => {
    const next = structuredClone(state.body<Profile>(profileDocId(profileId))!);
    let touched = false;
    for (const placement of next.groups.flatMap((group) => group.widgets)) {
      const option = placement.options["list"];
      if (placement.widget !== "notes" || option === undefined || !names(option)) continue;
      placement.options["list"] = clean;
      touched = true;
    }
    return touched ? [next] : [];
  });
  const changed = editNote(state, listId, (next) => (next.name = clean));
  for (const profile of profiles) changed.push(...committed(state, profileDocId(profile.id), cleanProfile(profile)));
  return changed;
}

/** The last list cannot be deleted. */
export function deleteList(state: HeadsetState, listId: string): string[] {
  const id = noteListDocId(listId);
  return state.noteLists().length > 1 && state.remove(id) ? [id] : [];
}

export function editProfile(state: HeadsetState, profileId: string, mutate: (profile: Profile) => void): string[] {
  const id = profileDocId(profileId);
  const current = state.body<Profile>(id);
  if (!current) return [];
  const next = structuredClone(current);
  mutate(next);
  return committed(state, id, cleanProfile({ ...next, id: current.id }));
}

/** Shipped profiles cannot be deleted. Deleting the active one switches to the first. */
export function deleteProfile(state: HeadsetState, profileId: string): string[] {
  const id = profileDocId(profileId);
  if (isShippedProfileId(profileId) || !state.remove(id)) return [];
  if (!equalsIgnoreCase(state.prefs.activeProfileId, profileId)) return [id];
  return [id, ...setPrefs(state, { activeProfileId: state.profileIds()[0]! })];
}

export function setPrefs(state: HeadsetState, change: Partial<Prefs>): string[] {
  return committed(state, PREFS_DOC_ID, cleanPrefs({ ...state.prefs, ...change }));
}

export function setWeather(state: HeadsetState, change: Partial<Weather>): string[] {
  const weather = state.body<Weather>(WEATHER_DOC_ID)!;
  return committed(state, WEATHER_DOC_ID, cleanWeather({ ...weather, ...change }));
}

/** The timer is in the headset's own time, so the engine runs on the headset's clock. */
export function editTimer(state: HeadsetState, action: "start" | "pause" | "reset"): string[] {
  const result = engine[action](state.body<Timer>(TIMER_DOC_ID)!, state.headsetNow());
  return result.ok && result.changed ? committed(state, TIMER_DOC_ID, result.timer) : [];
}

/** A countdown ending or a phase turning: stamped as automatic (6.2). */
export function tickTimer(state: HeadsetState): string[] {
  const result = engine.advance(state.body<Timer>(TIMER_DOC_ID)!, state.headsetNow());
  return result.changed ? committed(state, TIMER_DOC_ID, result.timer, true) : [];
}

/** Returns the new scan's id too. A scan over the cap removes the oldest (5.7). */
export function addScan(state: HeadsetState, scan: NewScan): { scanId: string; changed: string[] } {
  const scanId = scan.id ?? globalThis.crypto.randomUUID().replaceAll("-", "");
  const jpeg = scan.jpeg ? Buffer.from(scan.jpeg) : undefined;
  const body: Scan = cleanScan({
    id: scanId,
    savedUtcMs: scan.savedUtcMs ?? state.headsetNow(),
    label: scan.label,
    confidence: scan.confidence ?? 0.9,
    distanceMetres: scan.distanceMetres ?? 0,
    description: scan.description ?? emptyScanDescription(),
    notes: scan.notes ?? "",
    tags: scan.tags ?? [],
    ...(jpeg ? { picture: { sha256: sha256(jpeg).toString("hex"), bytes: jpeg.length } } : {}),
  });
  if (jpeg) state.pictures.set(scanId, jpeg);
  const id = scanDocId(scanId);
  return { scanId, changed: [...committed(state, id, body), ...evictScans(state)] };
}

export function deleteScan(state: HeadsetState, scanId: string): string[] {
  const id = scanDocId(scanId);
  return state.remove(id) ? [id] : [];
}
