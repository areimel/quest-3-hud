import { Timer as TimerIcon } from "lucide-react";
import { Skeleton } from "@/components/ui/skeleton";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { LoadFailed } from "../../components/LoadFailed";
import { Screen } from "../../components/Screen";
import { useOp } from "../../data/ops";
import { useLinkStatus } from "../../hooks/useLinkStatus";
import { CountdownCard } from "./CountdownCard";
import { PomodoroCard } from "./PomodoroCard";
import { timerDescription } from "./timerModel";
import { TimerPanel } from "./TimerPanel";
import { useLiveTimer } from "./useLiveTimer";

export default function TimerScreen() {
  const { data, error, loading, refresh } = useOp("timer.get");
  const link = useLinkStatus().state;
  return (
    <Screen title="Timer" description={timerDescription(link)}>
      <div className="flex w-full max-w-3xl flex-col gap-4">
        {data ? (
          <Remote timer={data.timer} />
        ) : loading ? (
          <Skeleton className="h-64 w-full" />
        ) : (
          <LoadFailed icon={TimerIcon} message={error?.message ?? "The timer could not be read."} retry={refresh} />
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
      {live.view.mode === "Countdown" && <CountdownCard label={timer.label} durationMs={timer.durationMs} running={live.controls.pause} />}
      {live.view.mode === "Pomodoro" && (
        <PomodoroCard workMs={timer.workMs} breakMs={timer.breakMs} allowed={live.controls.setPomodoro} />
      )}
      <p className="text-xs text-muted-foreground">
        Times follow this computer's clock. The headset adjusts them to its own.
      </p>
    </>
  );
}
