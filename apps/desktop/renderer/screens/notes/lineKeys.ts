// What a key does in a line. Pure.
export type LineAction = "insert" | "remove" | "up" | "down" | "move-up" | "move-down" | "tick";

export interface KeyPress {
  key: string;
  altKey: boolean;
  ctrlKey: boolean;
  metaKey: boolean;
  shiftKey: boolean;
  repeat: boolean;
  /** An input method is composing: its keys are not ours. */
  isComposing: boolean;
}

/** Null leaves the key to the field. `empty` is what the field shows now. */
export function lineAction(press: KeyPress, empty: boolean): LineAction | null {
  const { key, altKey, ctrlKey, metaKey, shiftKey, repeat, isComposing } = press;
  if (isComposing || shiftKey) return null;
  const command = ctrlKey || metaKey;
  if (key === "Enter") {
    if (altKey) return null;
    if (command) return "tick";
    return empty || repeat ? null : "insert";
  }
  if (command) return null;
  if (key === "ArrowUp") return altKey ? "move-up" : "up";
  if (key === "ArrowDown") return altKey ? "move-down" : "down";
  // A held Backspace stops at the empty line instead of eating the lines above.
  if (key === "Backspace" && empty && !altKey && !repeat) return "remove";
  return null;
}
