import { useState } from "react";
import {
  AlertDialog, AlertDialogAction, AlertDialogCancel, AlertDialogContent, AlertDialogDescription, AlertDialogFooter,
  AlertDialogHeader, AlertDialogTitle, AlertDialogTrigger,
} from "@/components/ui/alert-dialog";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import type { OpInput } from "@quest3hud/core/ops/registry";
import { useMutation } from "../../data/ops";
import { keyVariable, localServerInput, missing, type Provider } from "./aiModel";

/** One provider: its key (never shown), the local server's address and a test. */
export function ProviderCard({ provider, canStoreKeys }: { provider: Provider; canStoreKeys: boolean }) {
  const id = provider.id as OpInput<"ai.removeKey">["provider"];
  const save = useMutation("ai.setKey");
  const remove = useMutation("ai.removeKey");
  const test = useMutation("ai.testProvider");
  const [key, setKey] = useState("");
  const [address, setAddress] = useState<string | null>(null);
  const [result, setResult] = useState<{ ok: boolean; message: string } | null>(null);
  const local = provider.needsBaseUrl;
  const shownAddress = address ?? provider.baseUrl ?? "";
  const input = local ? localServerInput(provider.baseUrl, shownAddress, key) : key.trim() ? { provider: id, key: key.trim() } : null;
  const why = missing(provider);

  async function submit() {
    if (!input) return;
    setResult(null);
    if (!(await save.run(input))) return;
    setKey("");
    setAddress(null);
  }

  return (
    <form className="flex flex-col gap-3 rounded-md border p-3" onSubmit={(e) => { e.preventDefault(); void submit(); }}>
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="font-medium">{provider.label}</h3>
        <Badge variant={provider.hasKey ? "secondary" : "outline"}>{provider.hasKey ? "Key set" : provider.needsKey ? "No key" : "No key (optional)"}</Badge>
        <div className="ml-auto flex gap-2">
          {provider.hasKey && canStoreKeys && (
            <AlertDialog>
              <AlertDialogTrigger asChild><Button type="button" size="sm" variant="ghost" disabled={remove.pending}>Remove key</Button></AlertDialogTrigger>
              <AlertDialogContent>
                <AlertDialogHeader>
                  <AlertDialogTitle>Remove the {provider.label} key?</AlertDialogTitle>
                  <AlertDialogDescription>
                    The saved key is deleted from this computer. A key set in the {keyVariable(provider.id)} environment variable stays in use.
                  </AlertDialogDescription>
                </AlertDialogHeader>
                <AlertDialogFooter>
                  <AlertDialogCancel>Cancel</AlertDialogCancel>
                  <AlertDialogAction variant="destructive" onClick={() => { setResult(null); void remove.run({ provider: id }); }}>Remove key</AlertDialogAction>
                </AlertDialogFooter>
              </AlertDialogContent>
            </AlertDialog>
          )}
          <Button type="button" size="sm" variant="outline" disabled={!!why || test.pending} title={why ?? undefined}
            onClick={async () => { setResult(null); setResult((await test.run({ provider: id })) ?? null); }}>
            {test.pending ? "Testing…" : "Test"}
          </Button>
        </div>
      </div>
      {local && (
        <div className="grid gap-1">
          <Label htmlFor={`address-${id}`}>Server address</Label>
          <Input id={`address-${id}`} type="url" placeholder="http://localhost:11434/v1" value={shownAddress} onChange={(e) => setAddress(e.target.value)} />
          {provider.hasKey && input && "baseUrl" in input && <p className="text-xs text-muted-foreground">Changing the address removes the saved key.</p>}
        </div>
      )}
      {canStoreKeys && (
        <div className="grid gap-1">
          <Label htmlFor={`key-${id}`}>{local ? "API key (optional)" : "API key"}</Label>
          <Input id={`key-${id}`} type="password" autoComplete="off" spellCheck={false} maxLength={1000} value={key}
            placeholder={provider.hasKey ? "Enter a new key to replace it" : ""} onChange={(e) => setKey(e.target.value)} />
        </div>
      )}
      {(local || canStoreKeys) && <Button type="submit" size="sm" className="self-start" disabled={!input || save.pending}>Save</Button>}
      {result && <p role="status" className={`text-xs select-text ${result.ok ? "text-signal" : "text-destructive"}`}>{result.message}</p>}
    </form>
  );
}
