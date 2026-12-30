import { createContext, useContext } from "react";

/** Counts navigations. The shell provides it. */
export const NavigationSeq = createContext(0);

/**
 * Changes on every `navigate`, deep link and menu command. A screen lists it beside `itemId` in an
 * effect's dependencies, so that going to the same item again selects it again.
 */
export const useNavigationSeq = (): number => useContext(NavigationSeq);
