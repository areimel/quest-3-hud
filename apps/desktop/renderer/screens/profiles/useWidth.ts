import { useCallback, useState } from "react";

/** The width of the element the returned ref is put on, kept current. */
export function useWidth(): [(node: HTMLElement | null) => void | (() => void), number] {
  const [width, setWidth] = useState(0);
  const ref = useCallback((node: HTMLElement | null) => {
    if (!node) return;
    const observer = new ResizeObserver(([entry]) => entry && setWidth(entry.contentRect.width));
    observer.observe(node);
    return () => observer.disconnect();
  }, []);
  return [ref, width];
}
