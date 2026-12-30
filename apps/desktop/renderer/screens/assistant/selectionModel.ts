// Which chat the Assistant screen shows. Pure.

export interface Selection {
  /** Undefined until the newest chat is known; null is a chat not started yet. */
  selected: string | null | undefined;
  /** One per pick. The conversation is keyed by it, so a half-typed message survives a new chat getting its id. */
  view: number;
}

export type SelectionAction =
  | { type: "select"; threadId: string | null }
  | { type: "newest"; threadId: string | null }
  /** A first message made its chat. `view` is the one it was sent from. */
  | { type: "created"; threadId: string; view: number };

export function reduceSelection(state: Selection, action: SelectionAction): Selection {
  switch (action.type) {
    case "select":
      return { selected: action.threadId, view: state.view + 1 };
    case "newest":
      return state.selected === undefined ? { ...state, selected: action.threadId } : state;
    case "created":
      return action.view === state.view ? { ...state, selected: action.threadId } : state;
  }
}
