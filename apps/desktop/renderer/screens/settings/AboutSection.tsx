import { useEffect, useState } from "react";
import notices from "../../../THIRD_PARTY_NOTICES.md?raw";
import { brand, type LinkKey } from "../../../shared/brand";
import type { AppInfo } from "../../../shared/ipc/app";
import { Button } from "@/components/ui/button";
import { fire } from "../../shell/ipcSafe";
import { noticeTitles } from "./noticeTitles";
import { SettingsCard, SettingsRow } from "../../components/SettingsCard";

const LINKS: { key: LinkKey; label: string }[] = [{ key: "source", label: "Source code" }, { key: "issues", label: "Report an issue" }];

export function AboutSection() {
  const [info, setInfo] = useState<AppInfo | null>(null);
  useEffect(() => {
    window.app.invoke("app:info").then(setInfo, (e: unknown) => console.warn("app:info failed:", e));
  }, []);
  return (
    <SettingsCard title="About">
      <SettingsRow label={brand.name} hint={brand.copyright}>
        <span className="font-mono text-xs text-muted-foreground">
          v{info?.version ?? __APP_VERSION__}{info && ` · Electron ${info.electron}`}
        </span>
      </SettingsRow>
      <SettingsRow label="Links">
        {LINKS.map((l) => (
          <Button key={l.key} variant="link" onClick={() => fire(() => window.app.invoke("links:open", l.key), "Opening a link")}>{l.label}</Button>
        ))}
      </SettingsRow>
      <div>
        <p className="font-medium">Built with</p>
        <p className="text-xs text-muted-foreground">{noticeTitles(notices).join(", ")}</p>
      </div>
    </SettingsCard>
  );
}
