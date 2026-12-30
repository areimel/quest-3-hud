import { Bot } from "lucide-react";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";

export default function AssistantScreen() {
  return (
    <Screen title="Assistant" description="Chat with an AI about your HUD.">
      <EmptyState icon={Bot} message="The assistant is not set up yet." />
    </Screen>
  );
}
