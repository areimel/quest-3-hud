// The place search box: what is typed, and the query sent once typing pauses.
export const SEARCH_DELAY_MS = 400;

export interface Search {
  text: string;
  /** What has been asked for; null when nothing should be. */
  query: string | null;
}

export type SearchAction = { type: "type"; text: string } | { type: "settle" } | { type: "clear" };

export const emptySearch: Search = { text: "", query: null };

export function searchReducer(state: Search, action: SearchAction): Search {
  switch (action.type) {
    case "type":
      return { text: action.text, query: action.text.trim() ? state.query : null };
    case "settle":
      return { ...state, query: state.text.trim() || null };
    case "clear":
      return emptySearch;
  }
}

/** True while the text has not been sent yet, so a timer should run. */
export const waiting = ({ text, query }: Search): boolean => text.trim() !== "" && text.trim() !== query;

export type SearchStatus = "idle" | "pending" | "failed" | "none" | "results";

export function searchStatus(
  search: Search,
  reply: { places?: readonly unknown[]; failed: boolean },
): SearchStatus {
  if (!search.text.trim()) return "idle";
  if (waiting(search)) return "pending";
  if (reply.places) return reply.places.length ? "results" : "none";
  return reply.failed ? "failed" : "pending";
}

export function formatCoordinates(latitude: number, longitude: number): string {
  const part = (value: number, plus: string, minus: string) =>
    `${Math.abs(value).toFixed(2)}° ${value < 0 ? minus : plus}`;
  return `${part(latitude, "N", "S")}, ${part(longitude, "E", "W")}`;
}
