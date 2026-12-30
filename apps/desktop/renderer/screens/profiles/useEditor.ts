// One profile being edited: its data, the layout to draw and the one way to change it.
import { useCallback, useState } from "react";
import { toast } from "sonner";
import { invokeOp, useOp } from "../../data/ops";
import { useLatest } from "../../hooks/useLatest";
import { replyApplies } from "./editorModel";
import type { Command, Layout, ProfileData } from "./types";

export function useEditor(profileId: string | null) {
  const query = useOp("profiles.get", profileId === null ? null : { profileId }, {
    invalidatedBy: ["profiles", "profile", "prefs", "notes"],
  });
  const latest = useLatest(query.data);
  // The layout an edit returned, shown until the refetch brings newer data.
  const [applied, setApplied] = useState<{ base: ProfileData; layout: Layout } | null>(null);

  const apply = useCallback(async (command: Command): Promise<Layout | null> => {
    try {
      // The union pairs each name with its input; TypeScript cannot carry that through the call.
      const reply = await invokeOp(command.name as "profiles.removeGroup", command.input as { groupId: string });
      const shown = latest.current;
      if (shown && replyApplies(shown.profile.id, command)) setApplied({ base: shown, layout: reply.layout });
      return reply.layout;
    } catch (error) {
      const { message } = error as Error;
      toast.error(message, { id: message });
      return null;
    }
  }, [latest]);

  const layout = applied && applied.base === query.data ? applied.layout : query.data?.layout;
  return { ...query, layout, apply };
}
