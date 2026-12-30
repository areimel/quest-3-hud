import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { limits } from "@quest3hud/schema/contract";
import { useDraft } from "../../data/useDraft";
import { useMutation } from "../../data/ops";
import { countdownPresets, lengthText, refusalText, startsCountdown } from "./timerModel";

export function CountdownCard({ label, durationMs, running }: { label: string; durationMs: number; running: boolean }) {
  const set = useMutation("timer.setCountdown", { silent: true });
  const rename = useMutation("timer.setLabel");
  const name = useDraft(label, (next) => rename.run({ label: next }));
  /** Null while the field shows the stored length. */
  const [typed, setTyped] = useState<string | null>(null);
  const [edited, setEdited] = useState(false);
  const refusal = !edited && set.error ? refusalText(set.error.message) : null;

  async function apply(duration: number | string, start: boolean) {
    setEdited(false);
    if (await set.run({ duration, start: startsCountdown(start, running) })) setTyped(null);
  }

  return (
    <Card>
      <CardHeader><CardTitle role="heading" aria-level={2} className="font-display">Countdown</CardTitle></CardHeader>
      <CardContent className="flex flex-col gap-4">
        <form
          className="flex flex-wrap items-end gap-2"
          onSubmit={(event) => {
            event.preventDefault();
            void apply(typed ?? lengthText(durationMs), true);
          }}
        >
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="timer-length">Length</Label>
            <Input
              id="timer-length"
              className="w-40 font-mono"
              value={typed ?? lengthText(durationMs)}
              aria-invalid={refusal !== null}
              aria-describedby="timer-length-help"
              onChange={(e) => { setTyped(e.target.value); setEdited(true); }}
            />
          </div>
          <Button type="submit" disabled={set.pending}>Set and start</Button>
          <Button type="button" variant="outline" disabled={set.pending} onClick={() => void apply(typed ?? lengthText(durationMs), false)}>
            Set
          </Button>
        </form>
        <p id="timer-length-help" role={refusal ? "alert" : undefined} className={`text-xs ${refusal ? "text-destructive" : "text-muted-foreground"}`}>
          {refusal ?? "Such as 25:00, 5m, 1h30m or 90 (seconds). Setting a length restarts the countdown."}
        </p>
        <div className="flex flex-wrap gap-2" role="group" aria-label="Preset lengths">
          {countdownPresets.map((preset) => (
            <Button key={preset.seconds} variant="secondary" size="sm" disabled={set.pending} onClick={() => void apply(preset.seconds, false)}>
              {preset.label}
            </Button>
          ))}
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="timer-label">Name (optional)</Label>
          <Input
            id="timer-label"
            className="max-w-sm"
            maxLength={limits.timerLabelMaxLength}
            value={name.value}
            onChange={(e) => name.set(e.target.value)}
            {...name.bind}
          />
        </div>
      </CardContent>
    </Card>
  );
}
