import { Bot } from "lucide-react";
import { useEffect, useReducer } from "react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "../../components/EmptyState";
import { LoadFailed } from "../../components/LoadFailed";
import { Screen } from "../../components/Screen";
import { useOp } from "../../data/ops";
import { useNavigationSeq } from "../../shell/navigation";
import type { ScreenProps } from "../types";
import { Conversation } from "./Conversation";
import { chatReadiness } from "./readiness";
import { reduceSelection } from "./selectionModel";
import { ThreadList } from "./ThreadList";

export default function AssistantScreen({ itemId, navigate }: ScreenProps) {
  const providers = useOp("ai.providers");
  const threads = useOp("chat.threads");
  const [{ selected, view }, dispatch] = useReducer(reduceSelection, { selected: itemId ?? undefined, view: 0 });
  const newest = threads.data ? threads.data.threads[0]?.id ?? null : undefined;
  const visit = useNavigationSeq();

  useEffect(() => { if (itemId) select(itemId); }, [itemId, visit]);
  useEffect(() => { if (selected === undefined && newest !== undefined) dispatch({ type: "newest", threadId: newest }); }, [selected, newest]);

  function select(threadId: string | null) {
    dispatch({ type: "select", threadId });
  }

  const readiness = providers.data && chatReadiness(providers.data);

  function body() {
    if (providers.error && !providers.data) {
      return <LoadFailed icon={Bot} message={providers.error.message} retry={providers.refresh} />;
    }
    if (!readiness) return <Skeleton className="h-64" />;
    if (!readiness.ready) {
      return (
        <EmptyState icon={Bot} message={`${readiness.reason} The assistant needs an AI provider to answer.`}>
          <Button onClick={() => navigate("settings")}>Set up in App settings</Button>
          <p className="max-w-md text-xs text-muted-foreground">
            Your messages, and any HUD data the assistant reads to answer them, are sent to the provider you choose.
          </p>
        </EmptyState>
      );
    }
    return (
      <div className="relative min-h-96 flex-1">
        <div className="absolute inset-0 flex gap-4">
          <ThreadList threads={threads} selected={selected ?? null} onSelect={select} />
          {selected === undefined && !threads.error
            ? <Skeleton className="flex-1" />
            : <Conversation key={view} threadId={selected ?? null} provider={readiness.provider} onCreated={(threadId) => dispatch({ type: "created", threadId, view })} onNew={() => select(null)} />}
        </div>
      </div>
    );
  }

  return (
    <Screen title="Assistant" description="Chat with an AI that can read and change your HUD.">
      {body()}
    </Screen>
  );
}
