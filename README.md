# Fluxer Auto Presence (Windows 10/11)

Created by **ItsZoomi** (extended from upstream [letruxux/fluxer-rpc](https://github.com/letruxux/fluxer-rpc)).

Automatic, 1-second local Rich Presence for **Fluxer** on any 64-bit Windows 10/11 PC with a dark-themed **Windows GUI Installer & Control Panel**, **automatic status restore** on exit/shutdown/Fluxer close, and a **Wispbyte-hosted Emoji Uploader Bot** for game icons.

---

## Features

- **Automatic Local Detection** (`apps/presence-detector`)
  - **Steam & Non-Steam Games** — resolves real game names from Steam manifests + built-in catalog + smart fallback.
  - **Roblox** — live game name, player count, creator, account, and game icon.
  - **Discord RPC Bridge** — hosts `discord-ipc-0` locally when Discord isn't running, so games with built-in Discord RPC publish directly into Fluxer.
  - **Music & Media** — reads Windows GSMTC (Spotify, VLC, browsers, foobar2000, Media Player, etc.).
  - **YouTube & Browsers** — detects YouTube videos (including background tabs) and active browsers.
  - **Coding Editors & IDEs** — VS Code, Visual Studio, JetBrains, Unity, dnSpy, Zed, Neovim, and more.
  - **Privacy & Game Usernames** — optionally hide specific Roblox or Steam game titles (showing just `Playing Roblox` / `Playing Steam`) and display custom game/Roblox usernames (`· as <username>`).
- **Automatic Status Restore**
  - Captures your original Fluxer status & custom status before making any changes.
  - Restores your previous status automatically when you:
    - Exit Fluxer Auto Presence (from the System Tray or GUI)
    - Shut down, restart, or log off Windows (`WM_QUERYENDSESSION`)
    - Close the Fluxer desktop app / browser tab (and resumes live presence when you reopen Fluxer)
- **Windows Installer & Manager GUI** (`apps/desktop-gui`)
  - Self-contained single-file Windows 10/11 GUI (`FluxerRpcManager.exe`) — **no .NET, Node, or Bun required**.
  - Built-in 5-step Fluxer token guide with live token verification.
  - Live detected-activity monitor, saved-status preview, Start/Stop/Restart controls, Wispbyte Emoji Bot config, detector overrides, log viewer, and one-click uninstaller.
- **Wispbyte Emoji Uploader Bot** (`bot/wispbyte-emoji-bot`)
  - Zero-dependency Node.js 18+ bot designed for **Wispbyte** hosting.
  - Lives in your dedicated emoji server, uploads & caches game icons (Roblox / Discord RPC), auto-syncs on restart, and serves emoji IDs to connected clients over HTTP.

---

## Quick Install (Windows 10 / 11)

1. Download **`Fluxer-RPC-Windows.zip`** from the [Releases](../../releases) page.
2. Extract the entire ZIP folder.
3. Double-click **`FluxerRpcManager.exe`**.
4. Follow the built-in **Setup & Account** tab to paste & verify your Fluxer token, then click **Install / Save & Start**.

All files install cleanly to `%LOCALAPPDATA%\fluxer-rpc`.

---

## Hosting the Emoji Uploader Bot on Wispbyte

See [bot/wispbyte-emoji-bot/README.md](bot/wispbyte-emoji-bot/README.md) for the full Wispbyte deployment guide.

1. Upload `bot/wispbyte-emoji-bot/` to your Wispbyte Node.js server.
2. Set `BOT_TOKEN`, `GUILD_ID`, and optional `API_SECRET` in `.env` or Wispbyte startup variables.
3. Start with `node index.js`.
4. Paste `http://<your-wispbyte-ip>:<port>` into **Fluxer RPC Manager → Emoji Bot & Overrides → Emoji Bot URL**.

---

## Building from Source

Requires **.NET 10 SDK**, **Bun**, and **Python 3**:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1
```

This produces `dist\Fluxer-RPC-Windows.zip` containing standalone, zero-dependency Windows 10/11 executables.

---

## Credits

- **ItsZoomi** — Windows GUI Installer & Manager, Local Presence Detector, Discord IPC Bridge, Auto Status Restore, and Wispbyte Emoji Bot.
- **letruxux** — Upstream [fluxer-rpc](https://github.com/letruxux/fluxer-rpc) foundation.
