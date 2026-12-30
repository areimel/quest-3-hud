import { SendHorizontal, Square } from "lucide-react";
import { useImperativeHandle, useRef, useState, type Ref } from "react";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { CHAT_MESSAGE_MAX_LENGTH } from "@quest3hud/schema/chat";

export interface ComposerHandle {
  focus(): void;
  setText(text: string): void;
}

interface Props {
  onSend(text: string): void;
  onStop(): void;
  running: boolean;
  disabled: boolean;
  ref?: Ref<ComposerHandle>;
}

/** Holds the text being typed, so that a keystroke does not redraw the conversation. */
export function Composer({ onSend, onStop, running, disabled, ref }: Props) {
  const [value, setValue] = useState("");
  const area = useRef<HTMLTextAreaElement>(null);
  useImperativeHandle(ref, () => ({ focus: () => area.current?.focus(), setText: setValue }), []);
  return (
    <form className="mx-auto flex w-full max-w-3xl items-end gap-2" onSubmit={(e) => { e.preventDefault(); onSend(value); }}>
      <Textarea ref={area} aria-label="Message to the assistant" placeholder="Ask for a change to your HUD" rows={2}
        className="max-h-40 min-h-16 resize-none" maxLength={CHAT_MESSAGE_MAX_LENGTH} value={value} disabled={running || disabled}
        onChange={(e) => setValue(e.target.value)}
        onKeyDown={(e) => {
          if (e.key !== "Enter" || e.shiftKey || e.nativeEvent.isComposing) return;
          e.preventDefault();
          onSend(value);
        }} />
      {running
        ? <Button type="button" variant="outline" onClick={onStop}><Square aria-hidden="true" />Stop</Button>
        : <Button type="submit" disabled={disabled || !value.trim()}><SendHorizontal aria-hidden="true" />Send</Button>}
    </form>
  );
}
