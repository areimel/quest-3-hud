import { CircleAlert } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Skeleton } from "@/components/ui/skeleton";
import { LoadFailed } from "../../components/LoadFailed";
import { Screen } from "../../components/Screen";
import { useOp } from "../../data/ops";
import { useLinkStatus } from "../../hooks/useLinkStatus";
import type { ScreenProps } from "../types";
import { Editor } from "./Editor";
import { ProfileList } from "./ProfileList";
import { useEditor } from "./useEditor";

export default function ProfilesScreen({ itemId, navigate }: ScreenProps) {
  const list = useOp("profiles.list");
  const [picked, setPicked] = useState<string | null>(itemId);
  const profiles = list.data?.profiles ?? [];
  const activeId = profiles.find((p) => p.active)?.id ?? null;
  const selectedId = profiles.find((p) => p.id === picked)?.id ?? activeId;
  const editor = useEditor(selectedId);
  const offline = useLinkStatus().state === "offline";
  // The route follows the selection, so a repeated deep link to an earlier one is a change again.
  const open = useRef(false);
  useEffect(() => {
    open.current = true;
    return () => { open.current = false; };
  }, []);
  const select = (profileId: string) => {
    // A slow create or duplicate must not pull the user back from another screen.
    if (!open.current) return;
    setPicked(profileId);
    navigate("profiles", profileId);
  };

  useEffect(() => { if (itemId) setPicked(itemId); }, [itemId]);
  // Stays on the first profile shown, even if the headset switches to another.
  useEffect(() => { if (picked === null && activeId) setPicked(activeId); }, [picked, activeId]);

  const error = list.error ?? editor.error;
  const failed = error && (!list.data || !editor.data);

  return (
    <Screen
      title="Profiles"
      description={offline ? "Arrange widgets on the visor. The headset gets your changes when it reconnects." : "Arrange widgets on the visor."}
    >
      {failed ? (
        <LoadFailed icon={CircleAlert} message={error.message} retry={() => { list.refresh(); editor.refresh(); }} />
      ) : (
        <div className="@container">
          <div className="grid items-start gap-4 @5xl:grid-cols-[13rem_minmax(0,1fr)]">
            {list.data ? (
              <ProfileList profiles={profiles} selectedId={selectedId} onSelect={select} />
            ) : (
              <Skeleton className="h-40" />
            )}
            <div className="@container min-w-0">
              {editor.data && editor.layout ? (
                <Editor key={editor.data.profile.id} data={editor.data} layout={editor.layout} apply={editor.apply} />
              ) : (
                <Skeleton className="aspect-4/3 w-full" />
              )}
            </div>
          </div>
        </div>
      )}
    </Screen>
  );
}
