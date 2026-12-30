import { useState } from "react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import type { OpInput } from "@quest3hud/core/ops/registry";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { useMutation } from "../../data/ops";
import { addressNote, createRequestGate, hasUnsaved, keepIfEdited, keyVariable, localServerInput, missing, type Provider } from "./aiModel";

/** One provider: its key (never shown), the local server's address and a test. */
export function ProviderCard({ provider, canStoreKeys }: { provider: Provider; canStoreKeys: boolean }) {
  const id = provider.id as OpInput<"ai.removeKey">["provider"];
  const save = useMutation("ai.setKey");
  const remove = useMutation("ai.removeKey");
  const test = useMutation("ai.testProvider");
  const [key, setKey] = useState("");
  const [address, setAddress] = useState<string | null>(null);
  const [result, setResult] = useState<{ ok: boolean; message: string } | null>(null);
  const [gate] = useState(createRequestGate);
  const local = provider.needsBaseUrl;
  const shownAddress = address ?? provider.baseUrl ?? "";
  const input = local ? localServerInput(provider.baseUrl, shownAddress, key) : key.trim() ? { provider: id, key: key.trim() } : null;
  const why = missing(provider);
  const unsaved = hasUnsaved(provider.baseUrl, address, key);
  const note = local ? addressNote(provider.baseUrl, shownAddress) : null;

  /** A test of what was configured before is no longer an answer. */
  function outdate() {
    gate.invalidate();
    setResult(null);
  }

  async function submit() {
    if (!input) return;
    const sent = { key, address };
    outdate();
    const saved = await save.run(input);
    outdate();
    if (!saved) return;
    setKey((current) => keepIfEdited(current, sent.key, ""));
    setAddress((current) => keepIfEdited(current, sent.address, null));
  }

  async function runTest() {
    setResult(null);
    const current = gate.begin();
    const answer = await test.run({ provider: id });
    if (current()) setResult(answer ?? null);
  }

  return (
    <form className="flex flex-col gap-3 rounded-md border p-3" onSubmit={(e) => { e.preventDefault(); void submit(); }}>
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="font-medium">{provider.label}</h3>
        <Badge variant={provider.hasKey ? "secondary" : "outline"}>{provider.hasKey ? "Key set" : provider.needsKey ? "No key" : "No key (optional)"}</Badge>
        <div className="ml-auto flex gap-2">
          {provider.hasKey && canStoreKeys && (
            <ConfirmDialog
              trigger={<Button type="button" size="sm" variant="ghost" disabled={remove.pending}>Remove key</Button>}
              title={<>Remove the {provider.label} key?</>}
              description={<>The saved key is deleted from this computer. A key set in the {keyVariable(provider.id)} environment variable stays in use.</>}
              confirmLabel="Remove key"
              destructive
              pending={remove.pending}
              onConfirm={() => { outdate(); void remove.run({ provider: id }).then(outdate); }}
            />
          )}
          <Button type="button" size="sm" variant="outline" disabled={!!why || unsaved || test.pending}
            title={why ?? (unsaved ? "Save your changes first." : undefined)} onClick={() => void runTest()}>
            {test.pending ? "Testing…" : "Test"}
          </Button>
        </div>
      </div>
      {local && (
        <div className="grid gap-1">
          <Label htmlFor={`address-${id}`}>Server address</Label>
          <Input id={`address-${id}`} type="url" placeholder="http://localhost:11434/v1" value={shownAddress} onChange={(e) => setAddress(e.target.value)} />
          {provider.hasKey && input && "baseUrl" in input && <p className="text-xs text-muted-foreground">Changing the address removes the saved key.</p>}
          {note && <p className="text-xs text-muted-foreground">{note}</p>}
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
