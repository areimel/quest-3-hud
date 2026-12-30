import type { Command } from "./types";

/** A reply that arrives after another profile was opened must not be drawn on it. */
export const replyApplies = (shownProfileId: string | undefined, command: Command): boolean =>
  command.input.profileId === shownProfileId;
