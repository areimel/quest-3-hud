import { SHELL_COMMANDS, formatKey, goCommands, type CommandSpec } from "../../shared/commands";
import { CommandDialog, CommandEmpty, CommandGroup, CommandInput, CommandItem, CommandList, CommandShortcut } from "@/components/ui/command";
import { SCREENS } from "../screens/registry";

interface Props { open: boolean; onOpenChange(open: boolean): void; onRun(id: string): void }

export function CommandPalette({ open, onOpenChange, onRun }: Props) {
  const commands = [...goCommands(SCREENS), ...SHELL_COMMANDS.filter((c) => c.palette !== false)];
  const groups = [...new Set(commands.map((c) => c.group))];
  const mac = window.app.platform === "darwin";
  const run = (c: CommandSpec) => { onOpenChange(false); onRun(c.id); };
  return (
    <CommandDialog open={open} onOpenChange={onOpenChange} title="Command palette" description="Search for a command">
      <CommandInput placeholder="Type a command" />
      <CommandList>
        <CommandEmpty>No command matches.</CommandEmpty>
        {groups.map((group) => (
          <CommandGroup key={group} heading={group}>
            {commands.filter((c) => c.group === group).map((c) => (
              <CommandItem key={c.id} value={c.label} onSelect={() => run(c)}>
                {c.label}
                {c.accelerator && <CommandShortcut>{formatKey(c.accelerator, mac)}</CommandShortcut>}
              </CommandItem>
            ))}
          </CommandGroup>
        ))}
      </CommandList>
    </CommandDialog>
  );
}
