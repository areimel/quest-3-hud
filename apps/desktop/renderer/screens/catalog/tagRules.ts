// What the chip input accepts, by the headset's own cleaning and limits.
import { limits } from "@quest3hud/schema/contract";
import { flat, lowerInvariant } from "@quest3hud/schema/text";

export interface TagPlan {
  /** Cleaned tags to add, in order. */
  add: string[];
  /** Why the rest were refused; null when nothing was. */
  refusal: string | null;
  /** What stays in the input: the refused entries. */
  rest: string;
}

/** Splits typed or pasted text at commas and checks each tag against what the scan already has. */
export function planTags(text: string, current: readonly string[]): TagPlan {
  const add: string[] = [];
  const refused: string[] = [];
  let refusal: string | null = null;
  for (const entry of text.split(",")) {
    const tag = lowerInvariant(flat(entry, Number.MAX_SAFE_INTEGER));
    if (!tag) continue;
    const reason = current.includes(tag) || add.includes(tag) ? `This scan already has the tag "${tag}".`
      : tag.length > limits.scanTagMaxLength ? `A tag holds at most ${limits.scanTagMaxLength} characters.`
      : current.length + add.length >= limits.scanMaxTags ? `A scan holds at most ${limits.scanMaxTags} tags. Remove one first.`
      : null;
    if (reason) {
      refusal ??= reason;
      refused.push(tag);
    } else add.push(tag);
  }
  return { add, refusal, rest: refused.join(", ") };
}

export function suggestTags(typed: string, inUse: readonly string[], current: readonly string[], max = 6): string[] {
  const needle = lowerInvariant(typed.trim());
  return inUse.filter((tag) => !current.includes(tag) && tag.includes(needle)).slice(0, max);
}

/** Leaving the field keeps a half-typed tag, unless a suggestion is being picked or only the window lost focus. */
export const commitsOnBlur = ({ toSuggestion, stillActive }: { toSuggestion: boolean; stillActive: boolean }): boolean =>
  !toSuggestion && !stillActive;
