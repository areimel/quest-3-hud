import { useRef } from "react";

/** A ref that always holds the newest value, for callbacks registered once. */
export function useLatest<T>(value: T): { readonly current: T } {
  const ref = useRef(value);
  ref.current = value;
  return ref;
}
