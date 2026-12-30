// Puts keyboard focus on a `data-focus` control once an edit has been drawn.
import { useEffect, useState, type RefObject } from "react";

export function useFocusRestore(root: RefObject<HTMLElement | null>): (keys: string[]) => void {
  const [keys, setKeys] = useState<readonly string[]>([]);

  useEffect(() => {
    if (keys.length === 0) return;
    let frame = 0;
    let timer: ReturnType<typeof setTimeout> | undefined;
    let frames = 0;
    const focus = () => {
      const now = document.activeElement;
      if (now && now !== document.body && !now.closest("[data-focus]")) return;   // the user went elsewhere
      for (const key of keys) {
        const found = root.current?.querySelector<HTMLElement>(`[data-focus="${CSS.escape(key)}"]:not(:disabled)`);
        if (found) return found.focus();
      }
    };
    // A closing menu or dialog hands focus back to its trigger last, so wait for it to go.
    const wait = () => {
      if (frames++ < 60 && document.querySelector('[role="menu"], [role="alertdialog"]')) frame = requestAnimationFrame(wait);
      else timer = setTimeout(focus);
    };
    wait();
    return () => {
      cancelAnimationFrame(frame);
      clearTimeout(timer);
    };
  }, [keys, root]);

  return setKeys;
}
