import { Pause, Play, RotateCcw } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { TIMER_MODES, type TimerMode } from "@quest3hud/schema/contract";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { useMutation } from "../../data/ops";
import type { useLiveTimer } from "./useLiveTimer";

/** The readout, the mode and the start, pause and reset buttons. */
export function TimerPanel({ live }: { live: ReturnType<typeof useLiveTimer> }) {
  const { view, alert, controls } = live;
  const start = useMutation("timer.start");
  const pause = useMutation("timer.pause");
  const reset = useMutation("timer.reset");
  const acknowledge = useMutation("timer.acknowledge");
  const setMode = useMutation("timer.setMode");
  // The mode stays after the dialog closes, so that its words hold while it animates out.
  const [asking, setAsking] = useState<{ mode: TimerMode; open: boolean } | null>(null);
  const switchTo = (mode: TimerMode) => {
    if (controls.modeNeedsConfirm) setAsking({ mode, open: true });
    else void setMode.run({ mode });
  };
  const caption = view.detail ? `${view.caption} · ${view.detail}` : view.caption;

  return (
    <Card>
      <CardContent className="flex flex-col items-center gap-4">
        <ToggleGroup
          type="single"
          variant="outline"
          aria-label="Timer mode. Switching stops and resets the timer."
          title="Switching stops and resets the timer."
          value={view.mode}
          disabled={setMode.pending}
          onValueChange={(mode) => mode && switchTo(mode as TimerMode)}
        >
          {TIMER_MODES.map((mode) => <ToggleGroupItem key={mode} value={mode}>{mode}</ToggleGroupItem>)}
        </ToggleGroup>

        <div className="flex flex-col items-center">
          <p role="timer" className={`font-mono text-7xl tabular-nums ${view.urgent || alert ? "text-live" : ""}`}>
            {view.time}
          </p>
          <p className="text-muted-foreground">{caption}</p>
        </div>

        {view.mode !== "Stopwatch" && (
          <div
            role="progressbar"
            aria-label="Time used"
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={Math.round(view.progress * 100)}
            className="h-1 w-full max-w-md overflow-hidden rounded bg-muted"
          >
            <div className="h-full bg-primary" style={{ width: `${view.progress * 100}%` }} />
          </div>
        )}

        {alert && (
          <div role="alert" className="flex w-full max-w-md items-center gap-3 rounded-md border border-live p-3">
            <div className="min-w-0 flex-1">
              <p className="font-medium text-live">{alert.title}</p>
              <p className="break-words">{alert.message}</p>
            </div>
            <Button variant="outline" size="sm" disabled={acknowledge.pending} onClick={() => void acknowledge.run()}>
              Dismiss
            </Button>
          </div>
        )}

        <div className="flex gap-2">
          {controls.pause ? (
            <Button size="lg" disabled={pause.pending} onClick={() => void pause.run()}>
              <Pause aria-hidden="true" /> Pause
            </Button>
          ) : (
            <Button size="lg" disabled={!controls.start || start.pending} onClick={() => void start.run()}>
              <Play aria-hidden="true" /> {controls.startLabel}
            </Button>
          )}
          <Button size="lg" variant="outline" disabled={!controls.reset || reset.pending} onClick={() => void reset.run()}>
            <RotateCcw aria-hidden="true" /> Reset
          </Button>
        </div>
        <ConfirmDialog
          open={asking?.open ?? false}
          title={`Switch to ${asking?.mode}?`}
          description="This stops the timer and resets it to zero, here and in the headset."
          confirmLabel="Switch and reset"
          destructive
          onConfirm={() => { if (asking) void setMode.run({ mode: asking.mode }); }}
          onOpenChange={(open) => { if (!open) setAsking((old) => old && { ...old, open: false }); }}
        />
      </CardContent>
    </Card>
  );
}
