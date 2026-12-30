// Sample content for tests and the demo. The pictures are 8×8 one-colour JPEGs.
import type { NewScan } from "./edits.ts";
import type { SimulatedHeadset } from "./headset.ts";

export const RED_JPEG = Buffer.from(
  "/9j/4AAQSkZJRgABAQAAAAAAAAD/2wBDAAoHBwgHBgoICAgLCgoLDhgQDg0NDh0VFhEYIx8lJCIfIiEmKzcvJik0KSEiMEExNDk7Pj4+JS5ESUM8SDc9Pjv/2wBDAQoLCw4NDhwQEBw7KCIoOzs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozv/wAARCAAIAAgDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAb/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/8QAFQEBAQAAAAAAAAAAAAAAAAAABgf/xAAUEQEAAAAAAAAAAAAAAAAAAAAA/9oADAMBAAIRAxEAPwCVAHVmf//Z",
  "base64",
);
export const BLUE_JPEG = Buffer.from(
  "/9j/4AAQSkZJRgABAQAAAAAAAAD/2wBDAAoHBwgHBgoICAgLCgoLDhgQDg0NDh0VFhEYIx8lJCIfIiEmKzcvJik0KSEiMEExNDk7Pj4+JS5ESUM8SDc9Pjv/2wBDAQoLCw4NDhwQEBw7KCIoOzs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozs7Ozv/wAARCAAIAAgDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAf/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/8QAFQEBAQAAAAAAAAAAAAAAAAAABQf/xAAUEQEAAAAAAAAAAAAAAAAAAAAA/9oADAMBAAIRAxEAPwCYALMOf//Z",
  "base64",
);

export const SAMPLE_SCANS: readonly NewScan[] = [
  {
    label: "scissors",
    jpeg: RED_JPEG,
    confidence: 0.87,
    distanceMetres: 0.62,
    description: {
      name: "Scissors",
      category: "Hand tool",
      summary: "General-purpose scissors with plastic handles.",
      details: ["Stainless steel blades"],
    },
    notes: "Left drawer.",
    tags: ["tool"],
  },
  { label: "cup", jpeg: BLUE_JPEG, confidence: 0.71 },
];

export const SAMPLE_NOTE_LINES: readonly string[] = ["Order more flux", "Label the spare leads"];

/** Gives a headset some content of the wearer's own. */
export function addSampleContent(headset: SimulatedHeadset): void {
  for (const scan of SAMPLE_SCANS) headset.addScan(scan);
  for (const line of SAMPLE_NOTE_LINES) headset.addNoteLine("bench", line);
}
