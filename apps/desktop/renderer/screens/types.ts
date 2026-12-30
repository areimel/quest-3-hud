/** What the shell passes to every screen. */
export interface ScreenProps {
  /** From a deep link (quest3hud://open/<screen>/<itemId>) or `navigate`; null when none. */
  itemId: string | null;
  navigate(screen: string, itemId?: string): void;
}
