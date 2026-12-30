// Input fields shared by the profile operations.
import { sectionIdSchema } from "@quest3hud/schema/contract";
import { z } from "zod";

export const profileRef = z.string().min(1).describe("The profile's id, or its name");

export const profileId = profileRef
  .optional()
  .describe("The profile's id, or its name; the active profile if left out");

export const groupId = z.string().min(1).describe("The id of a widget group in the profile");

export const widgetIndex = z
  .int()
  .min(0)
  .describe("The widget's position in its group, counting from 0");

export const section = sectionIdSchema.describe(
  "A section of the visor; Centre is kept clear and holds no widgets",
);

export const delta = z
  .int()
  .describe("How many places to move: negative is towards the start, positive towards the end");
