import { useEffect, useRef } from "react";
import { toast } from "sonner";
import { confirmsToRaise, pendingConfirms } from "../screens/assistant/confirmModel";
import { useShownThread, useTurns } from "../screens/assistant/liveStore";
import { actionText } from "../screens/assistant/toolText";

/**
 * Tells of an assistant confirmation wherever the person is: a toast for one whose chat is not on
 * screen, and an announcement for one that is.
 */
export function ConfirmNotices({ navigate }: { navigate(screen: string, itemId?: string): void }) {
  const turns = useTurns();
  const shown = useShownThread();
  const raised = useRef(new Set<string>());
  const toasts = useRef(new Set<string>());
  const pending = pendingConfirms(turns);
  const onScreen = pending.filter((p) => p.threadId === shown);

  useEffect(() => {
    for (const request of confirmsToRaise(pending, shown, raised.current)) {
      raised.current.add(request.key);
      toasts.current.add(request.key);
      toast.warning("The assistant is waiting for your answer", {
        id: request.key,
        description: `${actionText(request.name, undefined)}: ${request.target}`,
        duration: Math.max(0, request.deadlineMs - Date.now()),
        action: { label: "Show", onClick: () => navigate("assistant", request.threadId) },
      });
    }
    // Takes down the toasts of requests that are answered, over, or now on screen.
    for (const key of toasts.current) {
      if (pending.some((p) => p.key === key && p.threadId !== shown)) continue;
      toasts.current.delete(key);
      toast.dismiss(key);
    }
  }, [turns, shown, navigate]);

  // Always in the page, so that filling it is announced.
  return (
    <div className="sr-only" aria-live="assertive">
      {onScreen.map((p) => <p key={p.key}>The assistant asks before it goes on: {p.target}. Allow or refuse.</p>)}
    </div>
  );
}
