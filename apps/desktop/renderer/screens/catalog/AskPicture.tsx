import { useState, type FormEvent } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useMutation } from "../../data/ops";
import { Working } from "./DescribeAgain";
import { appendToNotes, maxQuestionLength } from "./entryModel";

export function AskPicture({ id, notes, onNotes }: { id: string; notes: string; onNotes(value: string): void }) {
  const [question, setQuestion] = useState("");
  const [answer, setAnswer] = useState<string | null>(null);
  const [added, setAdded] = useState(false);
  const ask = useMutation("ai.askScan", { silent: true });

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!question.trim() || ask.pending) return;
    setAnswer(null);
    setAdded(false);
    const result = await ask.run({ scanId: id, question: question.trim() });
    if (result) setAnswer(result.answer);
  }

  const appended = answer === null ? null : appendToNotes(notes, answer);

  function add() {
    if (!appended) return;
    onNotes(appended.notes);
    setAdded(true);
    toast.success(appended.shortened ? "Added to notes, shortened to fit." : "Added to notes.");
  }

  return (
    <div className="flex flex-col gap-2">
      <form onSubmit={submit} className="flex flex-col gap-1.5">
        <Label htmlFor="scan-question">Ask about this picture</Label>
        <div className="flex gap-2">
          <Input id="scan-question" maxLength={maxQuestionLength} value={question} onChange={(e) => setQuestion(e.target.value)} />
          <Button type="submit" variant="outline" disabled={!question.trim() || ask.pending}>Ask</Button>
        </div>
      </form>
      {ask.pending && <Working text="Waiting for the answer." />}
      {ask.error && <p role="alert" className="text-sm text-destructive">{ask.error.message}</p>}
      {answer !== null && (
        <div className="flex flex-col items-start gap-2 rounded-md border p-3">
          <p role="status" className="text-sm break-words whitespace-pre-line">{answer}</p>
          <Button size="sm" variant="outline" disabled={added || !appended} onClick={add}>
            {added ? "Added to notes" : "Add to notes"}
          </Button>
          {!added && !appended && <p className="text-xs text-muted-foreground">The notes are full.</p>}
        </div>
      )}
    </div>
  );
}
