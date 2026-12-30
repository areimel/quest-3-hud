import { useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { SettingsCard, SettingsRow } from "../../components/SettingsCard";

/** Export, import, show folder and reset of the app's own preferences. Each says what happened in a toast, with the same words as its button. */
export function DataSection() {
  const [busy, setBusy] = useState(false);

  async function run(task: () => Promise<void>, failure: string): Promise<void> {
    setBusy(true);
    try { await task(); } catch (e) {
      console.error(failure, e);
      toast.error(failure);
    } finally { setBusy(false); }
  }

  const exportData = () => run(async () => {
    if ((await window.app.invoke("data:export")).saved) toast.success("Preferences exported");
  }, "Could not export the preferences. Check that the destination can be written to, then try again.");

  const importData = () => run(async () => {
    if ((await window.app.invoke("data:import")).imported) toast.success("Preferences imported");
  }, "Could not import that file. Choose a file made with Export preferences and try again.");

  const showFolder = () => run(() => window.app.invoke("data:show-folder"), "Could not open the folder. Open it from your file manager instead.");

  const reset = () => run(async () => {
    await window.app.invoke("data:reset");
    toast.success("Preferences reset");
  }, "Could not reset the preferences. Close the app and try again.");

  return (
    <SettingsCard title="App preferences">
      <p className="text-muted-foreground">This app's own preferences, such as appearance and the tray. HUD data is not included.</p>
      <SettingsRow label="Backup" hint="Save these preferences to one file, or load them from one.">
        <Button variant="outline" disabled={busy} onClick={exportData}>Export preferences</Button>
        <Button variant="outline" disabled={busy} onClick={importData}>Import preferences</Button>
      </SettingsRow>
      <SettingsRow label="Preferences folder" hint="Where this app keeps its own files.">
        <Button variant="outline" disabled={busy} onClick={showFolder}>Show folder</Button>
      </SettingsRow>
      <SettingsRow label="Reset" hint="Returns these preferences to their defaults.">
        <ConfirmDialog
          trigger={<Button variant="destructive" disabled={busy}>Reset preferences</Button>}
          title="Reset app preferences?"
          description="This app's preferences go back to their defaults. Your HUD data is not touched."
          confirmLabel="Reset preferences"
          destructive
          pending={busy}
          onConfirm={reset}
        />
      </SettingsRow>
    </SettingsCard>
  );
}
