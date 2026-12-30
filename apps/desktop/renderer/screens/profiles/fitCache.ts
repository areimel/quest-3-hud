// One `profiles.checkFit` answer per question, asked once until the layout changes.
import type { OpInput } from "@quest3hud/core/ops/registry";

export interface Fit {
  fits: boolean;
  reason: string | null;
}

export type FitQuestion = OpInput<"profiles.checkFit">;

export function createFitCache(ask: (question: FitQuestion) => Promise<Fit>) {
  const answers = new Map<string, Promise<Fit>>();
  return {
    get(question: FitQuestion): Promise<Fit> {
      const key = JSON.stringify([question.profileId, question.section, question.widget, question.groupId]);
      let answer = answers.get(key);
      if (!answer) {
        answer = ask(question);
        answers.set(key, answer);
        // A failed question is asked again next time.
        answer.catch(() => answers.delete(key));
      }
      return answer;
    },
    clear: () => answers.clear(),
  };
}
