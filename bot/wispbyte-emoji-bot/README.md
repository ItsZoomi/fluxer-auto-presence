# Fluxer Emoji Bot (Wispbyte Hosting)

Created by **ItsZoomi**.

This lightweight Node.js bot lives in your dedicated Fluxer emoji server and handles custom game-icon uploads (Roblox, Discord RPC games, etc.) for all connected **Fluxer Auto Presence** clients.

- **Zero npm dependencies** (pure Node.js 18+ built-in `http` and `fetch`)
- **Deduplicated & persistent cache** (`data/emoji-cache.json`, synced against the guild on startup)
- **Auto-pruning** when nearing your server's custom emoji cap (`MAX_GUILD_EMOJIS`)
- **Optional API key protection** (`API_SECRET`) and built-in rate limiting

---

## Deploying on Wispbyte

1. **Create a Fluxer Bot / Application** and invite it to your emoji server with **Manage Emojis** permission.
2. In **Wispbyte Panel**, create a **Node.js** server (Node 18, 20, or 22).
3. Upload the files in this folder (`index.js`, `package.json`, `.env.example`) to your Wispbyte server's root directory (File Manager or SFTP).
4. Set your **Startup Command** to:
   ```
   node index.js
   ```
5. Create a `.env` file (or set Startup Environment Variables in Wispbyte) with:
   ```ini
   BOT_TOKEN=your_bot_token_here
   GUILD_ID=your_emoji_server_id_here
   API_SECRET=optional_shared_secret
   FLUXER_API_BASE=https://web.fluxer.app/api
   ```
   > Wispbyte automatically injects `SERVER_PORT` — the bot listens on it automatically.
6. Start the server! You should see:
   ```
   [fluxer] Logged in as YourBot (...)
   [ready] Fluxer Emoji Bot (by ItsZoomi) listening on 0.0.0.0:<PORT>
   ```
7. Copy your Wispbyte server address (`http://<ip>:<port>`) and paste it into **Fluxer RPC Manager → Emoji Bot URL** (and your `API_SECRET` if you set one).

---

## API Endpoints

- `GET /health` — returns bot status and cached emoji count.
- `POST /emoji` — header `X-API-Key: <API_SECRET>` (if configured)
  ```json
  {
    "key": "roblox_10768160184",
    "displayName": "A Rhythm Game",
    "imageUrl": "https://tr.rbxcdn.com/..."
  }
  ```
  Returns:
  ```json
  {
    "emojiId": "1578478688133980160",
    "cached": false
  }
  ```
