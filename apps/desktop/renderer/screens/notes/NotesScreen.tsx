import { NotebookPen } from "lucide-react";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";

export default function NotesScreen() {
  return (
    <Screen title="Notes" description="Notes and to-do lists shown in the HUD.">
      <EmptyState icon={NotebookPen} message="No notes yet." />
    </Screen>
  );
}
