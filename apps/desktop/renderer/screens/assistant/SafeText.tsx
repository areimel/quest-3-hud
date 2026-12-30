import { memo, useMemo } from "react";
import { blocks, type Inline } from "./safeText";

const Line = ({ parts }: { parts: Inline[] }) => parts.map((p, i) =>
  p.kind === "code" ? <code key={i} className="rounded bg-muted px-1 py-0.5 font-mono text-[0.9em]">{p.text}</code> : <span key={i}>{p.text}</span>);

export const SafeText = memo(function SafeText({ text }: { text: string }) {
  const parsed = useMemo(() => blocks(text), [text]);
  return (
    <div className="flex flex-col gap-2 break-words select-text">
      {parsed.map((block, i) => {
        if (block.kind === "code") return <pre key={i} className="overflow-x-auto rounded-md bg-muted p-3 font-mono text-xs">{block.text}</pre>;
        if (block.kind === "paragraph") {
          return <p key={i} className="whitespace-pre-wrap">{block.lines.map((line, n) => <span key={n}>{n > 0 && <br />}<Line parts={line} /></span>)}</p>;
        }
        const items = block.items.map((item, n) => <li key={n}><Line parts={item} /></li>);
        return block.ordered
          ? <ol key={i} start={block.start} className="list-decimal pl-5">{items}</ol>
          : <ul key={i} className="list-disc pl-5">{items}</ul>;
      })}
    </div>
  );
});
