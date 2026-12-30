// The little of Markdown that replies use, as data. Model output is only ever rendered as text.
export type Inline = { kind: "text" | "code"; text: string };

export type Block =
  | { kind: "paragraph"; lines: Inline[][] }
  | { kind: "list"; ordered: boolean; start: number; items: Inline[][] }
  | { kind: "code"; text: string };

const FENCE = /^\s*```/;
const BULLET = /^\s*[-*•]\s+(.*)$/;
const NUMBERED = /^\s*(\d{1,9})[.)]\s+(.*)$/;

/** Splits on single backticks; an unmatched one stays as typed. */
export function inline(line: string): Inline[] {
  return line.split(/(`[^`]+`)/).filter(Boolean).map((piece) =>
    piece.length > 2 && piece.startsWith("`") && piece.endsWith("`")
      ? { kind: "code", text: piece.slice(1, -1) }
      : { kind: "text", text: piece });
}

export function blocks(source: string): Block[] {
  const out: Block[] = [];
  let open: Block | null = null;
  let code: string[] | null = null;
  const push = <B extends Block>(block: B): B => {
    out.push(block);
    open = block;
    return block;
  };
  for (const line of source.replace(/\r\n?/g, "\n").split("\n")) {
    if (code) {
      if (FENCE.test(line)) {
        push({ kind: "code", text: code.join("\n") });
        code = null;
        open = null;
      } else code.push(line);
      continue;
    }
    if (FENCE.test(line)) { code = []; open = null; continue; }
    if (!line.trim()) { open = null; continue; }
    const numbered = NUMBERED.exec(line);
    const item = numbered?.[2] ?? BULLET.exec(line)?.[1];
    const current = open as Block | null;
    if (item !== undefined) {
      const ordered = !!numbered;
      const list = current?.kind === "list" && current.ordered === ordered
        ? current
        : push({ kind: "list", ordered, start: numbered ? Number(numbered[1]) : 1, items: [] });
      list.items.push(inline(item));
    } else {
      const paragraph = current?.kind === "paragraph" ? current : push({ kind: "paragraph", lines: [] });
      paragraph.lines.push(inline(line));
    }
  }
  // A fence still open, as while streaming.
  if (code) out.push({ kind: "code", text: code.join("\n") });
  return out;
}
