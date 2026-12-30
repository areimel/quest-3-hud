import { SendHorizontal, Square } from "lucide-react";
import type { Ref } from "react";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { CHAT_MESSAGE_MAX_LENGTH } from "@quest3hud/schema/chat";

interface Props {
  value: string;
  onChange(value: string): void;
  onSend(): void;
  onStop(): void;
  running: boolean;
  disabled: boolean;
  ref?: Ref<HTMLTextAreaElement>;
}

export function Composer({ value, onChange, onSend, onStop, running, disabled, ref }: Props) {
  return (
    <form className="mx-auto flex w-full max-w-3xl items-end gap-2" onSubmit={(e) => { e.preventDefault(); onSend(); }}>
      <Textarea ref={ref} aria-label="Message to the assistant" placeholder="Ask for a change to your HUD" rows={2}
        className="max-h-40 min-h-16 resize-none" maxLength={CHAT_MESSAGE_MAX_LENGTH} value={value} disabled={running || disabled}
        onChange={(e) => onChange(e.target.value)}
        onKeyDown={(e) => {
          if (e.key !== "Enter" || e.shiftKey || e.nativeEvent.isComposing) return;
          e.preventDefault();
          onSend();
        }} />
      {running
        ? <Button type="button" variant="outline" onClick={onStop}><Square aria-hidden="true" />Stop</Button>
        : <Button type="submit" disabled={disabled || !value.trim()}><SendHorizontal aria-hidden="true" />Send</Button>}
    </form>
  );
}
