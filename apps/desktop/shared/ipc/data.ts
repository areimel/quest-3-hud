import { invoke } from "./define";

export const dataIpc = {
  "data:export": invoke<[], { saved: boolean }>(),       // save dialog in main
  "data:import": invoke<[], { imported: boolean }>(),
  "data:reset": invoke<[], void>(),                      // deletes settings and collections; emits changes
  "data:show-folder": invoke<[], void>(),                // shell.openPath(userData)
} as const;
