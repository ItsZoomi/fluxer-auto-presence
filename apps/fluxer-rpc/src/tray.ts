import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { spawn, type ChildProcess } from "node:child_process";
import { join } from "node:path";
import * as readline from "node:readline";
import { env, envPathIfWindows, logFilePath } from "./env";
import { hexToTerminal, Logger } from "./logger";
import { isPaused, togglePaused } from "./pause";
import iconPath from "../assets/tray-icon.ico" with { type: "file" };
import trayBinEmbedded from "../node_modules/systray/traybin/tray_windows_release.exe" with { type: "file" };

let exitHandler: (() => Promise<void> | void) | null = null;
let trayProc: ChildProcess | null = null;

export function registerExitHandler(fn: () => Promise<void> | void) {
  exitHandler = fn;
}

export function killTray() {
  try {
    trayProc?.kill();
    trayProc = null;
  } catch {}
}

function loadIcon(): string {
  try {
    return readFileSync(iconPath).toString("base64");
  } catch {
    return "";
  }
}

function ensureTrayBinary(): string | null {
  try {
    const dir = join(process.env.LOCALAPPDATA ?? "", "fluxer-rpc");
    if (!existsSync(dir)) mkdirSync(dir, { recursive: true });
    const dest = join(dir, "tray_windows_release.exe");
    if (!existsSync(dest)) {
      writeFileSync(dest, readFileSync(trayBinEmbedded));
    }
    return dest;
  } catch {
    return null;
  }
}

function openManagerGui(logger: Logger) {
  const dir = join(process.env.LOCALAPPDATA ?? "", "fluxer-rpc");
  const managerExe = join(dir, "FluxerRpcManager.exe");
  if (existsSync(managerExe)) {
    const child = spawn(managerExe, [], { detached: true, stdio: "ignore", cwd: dir });
    child.unref();
  } else {
    logger.warn("FluxerRpcManager.exe not found in install directory");
  }
}

if (env.RUN_MODE === "windows_exe") {
  const logger = new Logger(`${hexToTerminal("#400800")}[systray]${Logger.resetColor}`);
  try {
    const open = await import("open").then((e) => e.default);
    const binPath = ensureTrayBinary();

    if (!binPath) {
      logger.warn("Could not extract tray helper binary; continuing without tray icon.");
    } else {
      const menu = {
        icon: loadIcon(),
        title: "Fluxer Auto Presence",
        tooltip: "Fluxer Auto Presence — by ItsZoomi",
        items: [
          {
            title: "Fluxer Auto Presence (by ItsZoomi)",
            tooltip: "",
            checked: false,
            enabled: false,
          },
          {
            title: "Open Manager & Settings (GUI)",
            tooltip: "Open Fluxer RPC Manager",
            checked: false,
            enabled: true,
          },
          {
            title: "Pause presence",
            tooltip: "While checked, nothing is pushed to Fluxer",
            checked: isPaused(),
            enabled: true,
          },
          {
            title: "Open config (.env)",
            tooltip: "",
            checked: false,
            enabled: true,
          },
          {
            title: "Open logs",
            tooltip: "",
            checked: false,
            enabled: true,
          },
          {
            title: "GitHub (ItsZoomi)",
            tooltip: "",
            checked: false,
            enabled: true,
          },
          {
            title: "Exit (restore status)",
            tooltip: "Restores your previous Fluxer status and exits",
            checked: false,
            enabled: true,
          },
        ],
      };

      const proc = spawn(binPath, [], { windowsHide: true });
      trayProc = proc;

      proc.on("error", (err) => {
        logger.warn("Tray helper error (continuing without tray):", err.message);
        trayProc = null;
      });

      const sendLine = (obj: unknown) => {
        try {
          if (proc.stdin && !proc.killed) {
            proc.stdin.write(JSON.stringify(obj) + "\n");
          }
        } catch {}
      };

      if (proc.stdout) {
        const rl = readline.createInterface({ input: proc.stdout });
        rl.on("line", (line) => {
          try {
            const action = JSON.parse(line);
            if (action.type === "ready") {
              sendLine(menu);
            } else if (action.type === "clicked" && action.item) {
              switch (action.item.title) {
                case "Open Manager & Settings (GUI)":
                  openManagerGui(logger);
                  break;
                case "Pause presence": {
                  const paused = togglePaused();
                  logger.info(paused ? "presence paused" : "presence resumed");
                  sendLine({
                    type: "update-item",
                    seq_id: 2,
                    item: {
                      title: "Pause presence",
                      tooltip: "While checked, nothing is pushed to Fluxer",
                      checked: paused,
                      enabled: true,
                    },
                  });
                  break;
                }
                case "Open config (.env)":
                  open(envPathIfWindows);
                  break;
                case "Open logs":
                  open(logFilePath);
                  break;
                case "GitHub (ItsZoomi)":
                  open("https://github.com/ItsZoomi/fluxer-auto-presence");
                  break;
                case "Exit (restore status)":
                  if (exitHandler) {
                    void exitHandler();
                  } else {
                    process.exit(0);
                  }
                  break;
              }
            }
          } catch {}
        });
      }

      logger.info("tray ready!");
    }
  } catch (e) {
    logger.error("Failed to initialize tray:", e);
  }
}

process.on("exit", () => {
  killTray();
});
