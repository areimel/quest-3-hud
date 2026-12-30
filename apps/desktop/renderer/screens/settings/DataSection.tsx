import { useState } from "react";
import { toast } from "sonner";
import {
  AlertDialog, AlertDialogAction, AlertDialogCancel, AlertDialogContent, AlertDialogDescription, AlertDialogFooter,
  AlertDialogHeader, AlertDialogTitle, AlertDialogTrigger,
} from "@/components/ui/alert-dialog";
import { Button } from "@/components/ui/button";
import { SettingsCard, SettingsRow } from "./SettingsCard";

/** Export, import, show folder and reset. Each says what happened in a toast, with the same words as its button. */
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
    if ((await window.app.invoke("data:export")).saved) toast.success("Data exported");
  }, "Could not export your data. Check that the destination can be written to, then try again.");

  const importData = () => run(async () => {
    if ((await window.app.invoke("data:import")).imported) toast.success("Data imported");
  }, "Could not import that file. Choose a file made with Export data and try again.");

  const showFolder = () => run(() => window.app.invoke("data:show-folder"), "Could not open the data folder. Open it from your file manager instead.");

  const reset = () => run(async () => {
    await window.app.invoke("data:reset");
    toast.success("Data reset");
  }, "Could not reset your data. Close the app and try again.");

  return (
    <SettingsCard title="Data">
      <SettingsRow label="Backup" hint="Save your app data to one file, or load it from one.">
        <Button variant="outline" disabled={busy} onClick={exportData}>Export data</Button>
        <Button variant="outline" disabled={busy} onClick={importData}>Import data</Button>
      </SettingsRow>
      <SettingsRow label="Data folder" hint="Where this app keeps its files on this computer.">
        <Button variant="outline" disabled={busy} onClick={showFolder}>Show data folder</Button>
      </SettingsRow>
      <SettingsRow label="Reset" hint="Deletes your data and settings.">
        <AlertDialog>
          <AlertDialogTrigger asChild><Button variant="destructive" disabled={busy}>Reset all data</Button></AlertDialogTrigger>
          <AlertDialogContent>
            <AlertDialogHeader>
              <AlertDialogTitle>Reset all data?</AlertDialogTitle>
              <AlertDialogDescription>This permanently deletes your app data and settings. Export first if you may want them back.</AlertDialogDescription>
            </AlertDialogHeader>
            <AlertDialogFooter>
              <AlertDialogCancel>Cancel</AlertDialogCancel>
              <AlertDialogAction variant="destructive" onClick={reset}>Reset all data</AlertDialogAction>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      </SettingsRow>
    </SettingsCard>
  );
}
