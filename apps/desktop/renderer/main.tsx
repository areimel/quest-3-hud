import "@fontsource-variable/saira";
import "@fontsource/ibm-plex-sans/400.css";
import "@fontsource/ibm-plex-sans/500.css";
import "@fontsource/ibm-plex-sans/600.css";
import "@fontsource/ibm-plex-mono/400.css";
import "@fontsource/ibm-plex-mono/500.css";
import "./styles/theme.css";
import { createRoot } from "react-dom/client";
import { AppShell } from "./shell/AppShell";

// Set before the first paint so the window never flashes the wrong mode (main passes it to the preload).
document.documentElement.classList.toggle("dark", window.app.initialMode === "dark");

createRoot(document.getElementById("root")!).render(<AppShell />);
