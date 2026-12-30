import { Timer as TimerIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";
import { useOp } from "../../data/ops";
import { CountdownCard } from "./CountdownCard";
import { PomodoroCard } from "./PomodoroCard";
import { TimerPanel } from "./TimerPanel";
import { useLiveTimer } from "./useLiveTimer";

export default function TimerScreen() {
  const { data, error, loading, refresh } = useOp("timer.get");
  return (
    <Screen title="Timer" description="The timer the headset shows. Changes here reach it live.">
      <div className="flex w-full max-w-3xl flex-col gap-4">
        {data ? (
          <Remote timer={data.timer} />
        ) : loading ? (
          <Skeleton className="h-64 w-full" />
        ) : (
          <EmptyState icon={TimerIcon} message={error?.message ?? "The timer could not be read."}>
            <Button onClick={refresh}>Try again</Button>
          </EmptyState>
        )}
      </div>
    </Screen>
  );
}

function Remote({ timer }: { timer: Timer }) {
  const live = useLiveTimer(timer);
  return (
    <>
      <TimerPanel live={live} />
      {live.view.mode === "Countdown" && <CountdownCard label={timer.label} durationMs={timer.durationMs} />}
      {live.view.mode === "Pomodoro" && (
        <PomodoroCard workMs={timer.workMs} breakMs={timer.breakMs} allowed={live.controls.setPomodoro} />
      )}
      <p className="text-xs text-muted-foreground">
        Times follow this computer's clock. The headset adjusts them to its own.
      </p>
    </>
  );
}
