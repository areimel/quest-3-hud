import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { PortForm } from "./PortForm";

/** `portForm` is left out while pairing: changing the port would void the code on screen. */
export function ConnectionNote({ port, portForm }: { port: number; portForm?: { paired: boolean } }) {
  return (
    <Card>
      <CardHeader><CardTitle role="heading" aria-level={2} className="font-display">How it connects</CardTitle></CardHeader>
      <CardContent className="flex flex-col gap-4">
        <p className="text-muted-foreground">
          The headset talks straight to this PC over your Wi-Fi, using local addresses only, on port {port}.
        </p>
        <div>
          <h3 className="font-medium">If the headset cannot connect</h3>
          <ul className="mt-1 list-disc pl-5 text-muted-foreground">
            <li>Put the headset and this PC on the same network, not a guest network.</li>
            <li>Allow incoming connections on port {port} in this PC's firewall.</li>
            <li>Keep this app, or another HUD service on this PC, running.</li>
          </ul>
        </div>
        {portForm && <PortForm port={port} paired={portForm.paired} />}
      </CardContent>
    </Card>
  );
}
