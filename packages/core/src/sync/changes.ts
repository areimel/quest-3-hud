// Local changes waiting to be sent: the ids of each commit, kept together.

export interface ChangeQueue {
  /** The ids of one commit. */
  add(ids: readonly string[]): void;
  /** Everything queued, as groups that share no id; the queue is then empty. */
  take(): string[][];
}

export function createChangeQueue(): ChangeQueue {
  let groups: Set<string>[] = [];
  return {
    add(ids) {
      if (!ids.length) return;
      // Commits that touch the same document have to travel together.
      const shared = groups.filter((group) => ids.some((id) => group.has(id)));
      const merged = new Set([...shared.flatMap((group) => [...group]), ...ids]);
      groups = [...groups.filter((group) => !shared.includes(group)), merged];
    },
    take() {
      const taken = groups.map((group) => [...group]);
      groups = [];
      return taken;
    },
  };
}
