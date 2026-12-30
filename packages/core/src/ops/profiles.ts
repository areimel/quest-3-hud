// HUD profiles, widgets, groups and themes (protocol 5.3, 5.9).
import { layoutOps } from "./profiles/edits.ts";
import { manageOps } from "./profiles/manage.ts";
import { referenceOps } from "./profiles/reference.ts";
import { defineOps } from "./types.ts";

export const profileOps = defineOps(...manageOps, ...layoutOps, ...referenceOps);
