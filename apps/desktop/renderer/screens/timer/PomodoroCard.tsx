import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useMutation } from "../../data/ops";
import { lengthText } from "./timerModel";

interface Props {
  workMs: number;
  breakMs: number;
  /** False while a session is under way. */
  allowed: boolean;
}

export function PomodoroCard({ workMs, breakMs, allowed }: Props) {
  const set = useMutation("timer.setPomodoro", { silent: true });
  /** Null while a field shows the stored length. */
  const [work, setWork] = useState<string | null>(null);
  const [rest, setRest] = useState<string | null>(null);
  const [edited, setEdited] = useState(false);
  const refusal = !edited && set.error ? set.error.message : null;

  async function save() {
    setEdited(false);
    if (await set.run({ work: work ?? lengthText(workMs), break: rest ?? lengthText(breakMs) })) {
      setWork(null);
      setRest(null);
    }
  }

  const field = (id: string, label: string, value: string, change: (text: string) => void) => (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      <Input
        id={id}
        className="w-32 font-mono"
        value={value}
        disabled={!allowed}
        aria-describedby="pomodoro-help"
        onChange={(e) => { change(e.target.value); setEdited(true); }}
      />
    </div>
  );

  return (
    <Card>
      <CardHeader><CardTitle role="heading" aria-level={2} className="font-display">Pomodoro lengths</CardTitle></CardHeader>
      <CardContent className="flex flex-col gap-3">
        <form className="flex flex-wrap items-end gap-2" onSubmit={(e) => { e.preventDefault(); void save(); }}>
          {field("pomodoro-work", "Work", work ?? lengthText(workMs), setWork)}
          {field("pomodoro-break", "Break", rest ?? lengthText(breakMs), setRest)}
          <Button type="submit" disabled={!allowed || set.pending || (work === null && rest === null)}>Save lengths</Button>
        </form>
        <p id="pomodoro-help" role={refusal ? "alert" : undefined} className={`text-xs ${refusal ? "text-destructive" : "text-muted-foreground"}`}>
          {refusal ?? (allowed ? "Such as 25:00 or 5m." : "Reset the Pomodoro to change its lengths.")}
        </p>
      </CardContent>
    </Card>
  );
}
