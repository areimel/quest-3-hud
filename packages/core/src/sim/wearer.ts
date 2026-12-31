// What the wearer does on the simulated headset. Each edit is stamped and sent at once when the
// link is up, and otherwise travels with the next manifest.
import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import type { Profile } from "@quest3hud/schema/documents/profile";
import type { Weather } from "@quest3hud/schema/documents/weather";

import * as edits from "./edits.ts";
import type { NewScan } from "./edits.ts";
import type { HeadsetState } from "./state.ts";

export abstract class WearerEdits {
  protected abstract readonly state: HeadsetState;
  /** Sends and announces the changed documents; false if there are none. */
  protected abstract publish(ids: string[]): boolean;

  // False means nothing changed or the headset refused.

  editNote(listId: string, mutate: (list: NoteList) => void): boolean {
    return this.publish(edits.editNote(this.state, listId, mutate));
  }

  addNoteLine(listId: string, text: string, isCheckbox = true): boolean {
    return this.publish(edits.addNoteLine(this.state, listId, text, isCheckbox));
  }

  tickLine(listId: string, index: number, done?: boolean): boolean {
    return this.publish(edits.tickLine(this.state, listId, index, done));
  }

  renameList(listId: string, name: string): boolean {
    return this.publish(edits.renameList(this.state, listId, name));
  }

  deleteList(listId: string): boolean {
    return this.publish(edits.deleteList(this.state, listId));
  }

  editProfile(profileId: string, mutate: (profile: Profile) => void): boolean {
    return this.publish(edits.editProfile(this.state, profileId, mutate));
  }

  deleteProfile(profileId: string): boolean {
    return this.publish(edits.deleteProfile(this.state, profileId));
  }

  setPrefs(change: Partial<Prefs>): boolean {
    return this.publish(edits.setPrefs(this.state, change));
  }

  setWeather(change: Partial<Weather>): boolean {
    return this.publish(edits.setWeather(this.state, change));
  }

  timerStart(): boolean {
    return this.publish(edits.editTimer(this.state, "start"));
  }

  timerPause(): boolean {
    return this.publish(edits.editTimer(this.state, "pause"));
  }

  timerReset(): boolean {
    return this.publish(edits.editTimer(this.state, "reset"));
  }

  /** Applies a countdown or phase that has ended, as the headset's timer service does. */
  timerTick(): boolean {
    return this.publish(edits.tickTimer(this.state));
  }

  /** Returns the new scan's id. */
  addScan(scan: NewScan): string {
    const { scanId, changed } = edits.addScan(this.state, scan);
    this.publish(changed);
    return scanId;
  }

  deleteScan(scanId: string): boolean {
    return this.publish(edits.deleteScan(this.state, scanId));
  }
}
