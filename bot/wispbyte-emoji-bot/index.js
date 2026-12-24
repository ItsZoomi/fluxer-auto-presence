"use strict";

/**
 * Fluxer Auto Presence — Emoji Uploader Bot (Wispbyte Edition)
 * Created by ItsZoomi
 *
 * Lives in your dedicated Fluxer emoji server and handles custom game-icon emoji
 * uploads (Roblox, Discord RPC games, etc.) via a lightweight HTTP API so users
 * don't have to manage their own emoji server.
 *
 * Zero external npm dependencies — runs directly on Node.js 18+ (standard Wispbyte Node egg).
 */

const http = require("node:http");
const fs = require("node:fs");
const path = require("node:path");
const { URL } = require("node:url");

// ---- Lightweight .env loader (no external dependencies required) ----
function loadDotEnv() {
  const envFile = path.join(__dirname, ".env");
  if (!fs.existsSync(envFile)) return;
  const lines = fs.readFileSync(envFile, "utf8").split(/\r?\n/);
  for (const raw of lines) {
    const line = raw.trim();
    if (!line || line.startsWith("#")) continue;
    const eq = line.indexOf("=");
    if (eq <= 0) continue;
    const key = line.slice(0, eq).trim();
    const val = line.slice(eq + 1).trim().replace(/^["']|["']$/g, "");
    if (!(key in process.env) || process.env[key] === "") {
      process.env[key] = val;
    }
  }
}

loadDotEnv();

const BOT_TOKEN = (process.env.BOT_TOKEN || "").trim();
const GUILD_ID = (process.env.GUILD_ID || "1578478664759128064").trim();
const API_BASE = (process.env.FLUXER_API_BASE || "https://web.fluxer.app/api").replace(/\/+$/, "");
const API_SECRET = (process.env.API_SECRET || "").trim();
const PORT = Number.parseInt(process.env.SERVER_PORT || process.env.PORT || "3000", 10);
const MAX_GUILD_EMOJIS = Number.parseInt(process.env.MAX_GUILD_EMOJIS || "480", 10);
const MAX_IMAGE_BYTES = 512 * 1024; // 512 KB
const MAX_BODY_BYTES = 1024 * 1024; // 1 MB JSON body

if (!BOT_TOKEN) {
  console.error("[FATAL] BOT_TOKEN must be set in environment variables or .env");
  process.exit(1);
}

const AUTH_HEADER =
  BOT_TOKEN.startsWith("Bot ") || BOT_TOKEN.startsWith("flx_")
    ? BOT_TOKEN
    : `Bot ${BOT_TOKEN}`;

const DATA_DIR = path.join(__dirname, "data");
const CACHE_PATH = path.join(DATA_DIR, "emoji-cache.json");

/** @type {Record<string, { emojiId: string, name: string, updatedAt: string }>} */
let cache = {};
/** Live index of emojis already on the Fluxer Presence server (reused without re-uploading) */
const guildByName = new Map();
const guildBySuffix = new Map();
/** @type {Map<string, Promise<string | null>>} */
const inFlight = new Map();
let botIdentity = "unknown";

// Simple per-IP sliding window rate limiter (60 req / min)
const rateBuckets = new Map();
function isRateLimited(ip) {
  const now = Date.now();
  const windowMs = 60_000;
  let hits = rateBuckets.get(ip) || [];
  hits = hits.filter((t) => now - t < windowMs);
  if (hits.length >= 60) {
    rateBuckets.set(ip, hits);
    return true;
  }
  hits.push(now);
  rateBuckets.set(ip, hits);
  return false;
}

function loadCache() {
  try {
    if (!fs.existsSync(CACHE_PATH)) return;
    const parsed = JSON.parse(fs.readFileSync(CACHE_PATH, "utf8"));
    if (parsed && typeof parsed === "object") {
      cache = parsed;
    }
  } catch (err) {
    console.warn("[cache] Failed to load cache:", err.message);
  }
}

function saveCache() {
  try {
    fs.mkdirSync(DATA_DIR, { recursive: true });
    const tmp = `${CACHE_PATH}.tmp`;
    fs.writeFileSync(tmp, JSON.stringify(cache, null, 2), "utf8");
    fs.renameSync(tmp, CACHE_PATH);
  } catch (err) {
    console.warn("[cache] Failed to save cache:", err.message);
  }
}

function stableHash(value) {
  let hash = 2166136261 >>> 0;
  for (let i = 0; i < value.length; i++) {
    hash ^= value.charCodeAt(i);
    hash = Math.imul(hash, 16777619) >>> 0;
  }
  return hash.toString(16).padStart(8, "0");
}

function buildEmojiName(displayName, key) {
  let cleaned = String(displayName || "game")
    .toLowerCase()
    .replace(/[^a-z0-9_]/g, "_")
    .replace(/^_+|_+$/g, "");
  if (cleaned.length < 2) cleaned = "game";
  const suffix = stableHash(String(key));
  const maxBase = Math.max(2, 32 - suffix.length - 1);
  if (cleaned.length > maxBase) cleaned = cleaned.slice(0, maxBase);
  return `${cleaned}_${suffix}`;
}

function fluxerHeaders(extra = {}) {
  return {
    Authorization: AUTH_HEADER,
    Origin: "https://fluxer.com",
    "User-Agent": "FluxerEmojiBot/1.0 (by ItsZoomi)",
    ...extra,
  };
}

function detectImageMime(buf) {
  if (!buf || buf.length < 12) return null;
  // PNG
  if (buf[0] === 0x89 && buf[1] === 0x50 && buf[2] === 0x4e && buf[3] === 0x47) {
    return "image/png";
  }
  // JPEG
  if (buf[0] === 0xff && buf[1] === 0xd8 && buf[2] === 0xff) {
    return "image/jpeg";
  }
  // GIF
  if (buf[0] === 0x47 && buf[1] === 0x49 && buf[2] === 0x46) {
    return "image/gif";
  }
  // WEBP
  if (
    buf[0] === 0x52 && buf[1] === 0x49 && buf[2] === 0x46 && buf[3] === 0x46 &&
    buf[8] === 0x57 && buf[9] === 0x45 && buf[10] === 0x42 && buf[11] === 0x50
  ) {
    return "image/webp";
  }
  return null;
}

function isAllowedRemoteUrl(rawUrl) {
  try {
    const parsed = new URL(rawUrl);
    if (parsed.protocol !== "https:" && parsed.protocol !== "http:") return false;
    const host = parsed.hostname.toLowerCase();
    if (
      host === "localhost" ||
      host === "::1" ||
      host.startsWith("127.") ||
      host.startsWith("10.") ||
      host.startsWith("192.168.") ||
      host.startsWith("169.254.") ||
      /^172\.(1[6-9]|2\d|3[0-1])\./.test(host) ||
      host.endsWith(".local")
    ) {
      return false;
    }
    return true;
  } catch {
    return false;
  }
}

function cleanDisplaySlug(displayName) {
  return String(displayName || "")
    .toLowerCase()
    .replace(/[^a-z0-9_]/g, "_")
    .replace(/^_+|_+$/g, "");
}

function indexGuildEmoji(id, name) {
  const lower = String(name || "").toLowerCase();
  const emojiId = String(id || "");
  if (!lower || !emojiId) return;
  guildByName.set(lower, emojiId);
  const lastUnderscore = lower.lastIndexOf("_");
  if (lastUnderscore > 0 && lastUnderscore < lower.length - 1) {
    const suffix = lower.slice(lastUnderscore + 1);
    if (/^[0-9a-f]{8}$/.test(suffix) || /^\d{6,}$/.test(suffix)) {
      guildBySuffix.set(suffix, { emojiId, name: lower });
    }
  }
}

function findExistingGuildEmoji(cleanKey, displayName) {
  const expectedName = buildEmojiName(displayName, cleanKey).toLowerCase();
  if (guildByName.has(expectedName)) {
    return { emojiId: guildByName.get(expectedName), name: expectedName };
  }

  // Match by 8-char FNV-1a hash suffix (e.g. jujutsu_shenanigans_1781c0e3)
  const hashSuffix = stableHash(cleanKey).toLowerCase();
  if (guildBySuffix.has(hashSuffix)) {
    return guildBySuffix.get(hashSuffix);
  }

  // Match legacy numeric Roblox universeId suffix (e.g. a_rhythm_game_10768160184)
  const numericKey = cleanKey.toLowerCase();
  if (/^\d{6,}$/.test(numericKey) && guildBySuffix.has(numericKey)) {
    return guildBySuffix.get(numericKey);
  }

  // Match exact cleaned slug (e.g. voiid_chronicles)
  const slug = cleanDisplaySlug(displayName);
  if (slug.length >= 3 && guildByName.has(slug)) {
    return { emojiId: guildByName.get(slug), name: slug };
  }

  return null;
}

async function syncGuildEmojis() {
  try {
    const meRes = await fetch(`${API_BASE}/v1/users/@me`, { headers: fluxerHeaders() });
    if (meRes.ok) {
      const me = await meRes.json();
      botIdentity = `${me.username || "bot"} (${me.id || "?"})`;
      console.log(`[fluxer] Logged in as ${botIdentity}`);
    } else {
      console.warn(`[fluxer] Could not verify bot identity: HTTP ${meRes.status}`);
    }

    const res = await fetch(`${API_BASE}/v1/guilds/${GUILD_ID}/emojis`, {
      headers: fluxerHeaders(),
    });
    if (!res.ok) {
      console.warn(`[fluxer] Could not list guild emojis: HTTP ${res.status}`);
      return;
    }

    const emojis = await res.json();
    if (!Array.isArray(emojis)) return;

    guildByName.clear();
    guildBySuffix.clear();
    const existingIds = new Set();
    for (const e of emojis) {
      const id = String(e.id || "");
      const name = String(e.name || "");
      if (!id || !name) continue;
      existingIds.add(id);
      indexGuildEmoji(id, name);
    }

    // Remove stale cache entries whose emoji was deleted from the guild
    let pruned = 0;
    for (const [key, entry] of Object.entries(cache)) {
      if (!existingIds.has(String(entry.emojiId))) {
        delete cache[key];
        pruned++;
      }
    }

    // Update ids for cached names
    for (const entry of Object.values(cache)) {
      const lower = String(entry.name || "").toLowerCase();
      if (guildByName.has(lower)) {
        entry.emojiId = guildByName.get(lower);
      }
    }

    if (pruned > 0) saveCache();
    console.log(
      `[fluxer] Synced Fluxer Presence (${GUILD_ID}): ${emojis.length} server emojis indexed, ${Object.keys(cache).length} cached keys.`
    );
  } catch (err) {
    console.warn("[fluxer] Guild sync error:", err.message);
  }
}

async function pruneOldestIfNeeded() {
  const entries = Object.entries(cache);
  if (entries.length < MAX_GUILD_EMOJIS) return;

  entries.sort((a, b) => String(a[1].updatedAt).localeCompare(String(b[1].updatedAt)));
  const [oldestKey, oldestVal] = entries[0];
  try {
    await fetch(`${API_BASE}/v1/guilds/${GUILD_ID}/emojis/${oldestVal.emojiId}`, {
      method: "DELETE",
      headers: fluxerHeaders(),
    });
    delete cache[oldestKey];
    saveCache();
    console.log(`[fluxer] Pruned oldest emoji ${oldestVal.name} (${oldestVal.emojiId})`);
  } catch (err) {
    console.warn("[fluxer] Prune failed:", err.message);
  }
}

async function downloadImage(url) {
  if (!isAllowedRemoteUrl(url)) {
    throw new Error("Blocked or invalid image URL");
  }
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 10_000);
  try {
    const res = await fetch(url, {
      headers: { "User-Agent": "FluxerEmojiBot/1.0 (by ItsZoomi)" },
      signal: controller.signal,
    });
    if (!res.ok) throw new Error(`Image download HTTP ${res.status}`);
    const arrayBuf = await res.arrayBuffer();
    const buf = Buffer.from(arrayBuf);
    if (buf.length === 0 || buf.length > MAX_IMAGE_BYTES) {
      throw new Error(`Image size out of bounds (${buf.length} bytes)`);
    }
    return buf;
  } finally {
    clearTimeout(timeout);
  }
}

async function getOrUploadEmoji({ key, displayName, imageUrl, imageBase64 }) {
  const cleanKey = String(key || "").trim();
  if (!cleanKey) throw new Error("Missing key");

  if (cache[cleanKey]?.emojiId) {
    return { emojiId: cache[cleanKey].emojiId, cached: true };
  }

  // Reuse any existing emoji already uploaded in the Fluxer Presence server
  const existing = findExistingGuildEmoji(cleanKey, displayName);
  if (existing) {
    cache[cleanKey] = {
      emojiId: existing.emojiId,
      name: existing.name,
      updatedAt: new Date().toISOString(),
    };
    saveCache();
    console.log(`[reuse] ${displayName || cleanKey} -> ${existing.name} (id=${existing.emojiId})`);
    return { emojiId: existing.emojiId, cached: true };
  }

  if (inFlight.has(cleanKey)) {
    const emojiId = await inFlight.get(cleanKey);
    return { emojiId, cached: true };
  }

  const task = (async () => {
    let buf;
    if (imageBase64) {
      const stripped = String(imageBase64).replace(/^data:image\/[a-zA-Z0-9+.-]+;base64,/, "");
      buf = Buffer.from(stripped, "base64");
    } else if (imageUrl) {
      buf = await downloadImage(imageUrl);
    } else {
      throw new Error("Provide either imageUrl or imageBase64");
    }

    if (buf.length === 0 || buf.length > MAX_IMAGE_BYTES) {
      throw new Error(`Image too large (${buf.length} bytes, max ${MAX_IMAGE_BYTES})`);
    }

    const mime = detectImageMime(buf);
    if (!mime) {
      throw new Error("Unsupported image format (PNG, JPEG, GIF, or WEBP required)");
    }

    const name = buildEmojiName(displayName, cleanKey);
    await pruneOldestIfNeeded();

    const dataUri = `data:${mime};base64,${buf.toString("base64")}`;
    const res = await fetch(`${API_BASE}/v1/guilds/${GUILD_ID}/emojis`, {
      method: "POST",
      headers: fluxerHeaders({ "Content-Type": "application/json" }),
      body: JSON.stringify({ name, image: dataUri }),
    });

    if (!res.ok) {
      const errText = await res.text().catch(() => "");
      throw new Error(`Fluxer upload failed: HTTP ${res.status} ${errText}`);
    }

    const created = await res.json();
    const emojiId = String(created.id || "");
    if (!emojiId) throw new Error("Fluxer response missing emoji id");

    cache[cleanKey] = {
      emojiId,
      name,
      updatedAt: new Date().toISOString(),
    };
    indexGuildEmoji(emojiId, name);
    saveCache();
    console.log(`[upload] ${displayName || cleanKey} -> ${name} (id=${emojiId})`);
    return emojiId;
  })();

  inFlight.set(cleanKey, task);
  try {
    const emojiId = await task;
    return { emojiId, cached: false };
  } finally {
    inFlight.delete(cleanKey);
  }
}

function sendJson(res, status, payload) {
  const body = JSON.stringify(payload);
  res.writeHead(status, {
    "Content-Type": "application/json; charset=utf-8",
    "Content-Length": Buffer.byteLength(body),
  });
  res.end(body);
}

function readJsonBody(req) {
  return new Promise((resolve, reject) => {
    const chunks = [];
    let total = 0;
    req.on("data", (chunk) => {
      total += chunk.length;
      if (total > MAX_BODY_BYTES) {
        reject(new Error("Payload too large"));
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });
    req.on("end", () => {
      try {
        const raw = Buffer.concat(chunks).toString("utf8");
        resolve(raw ? JSON.parse(raw) : {});
      } catch {
        reject(new Error("Invalid JSON body"));
      }
    });
    req.on("error", reject);
  });
}

const server = http.createServer(async (req, res) => {
  const ip = req.headers["x-forwarded-for"] || req.socket.remoteAddress || "unknown";
  const pathname = (req.url || "/").split("?")[0];

  if (req.method === "GET" && (pathname === "/" || pathname === "/health")) {
    return sendJson(res, 200, {
      ok: true,
      service: "fluxer-emoji-bot",
      author: "ItsZoomi",
      bot: botIdentity,
      guildId: GUILD_ID,
      serverEmojis: guildByName.size,
      cachedEmojis: Object.keys(cache).length,
    });
  }

  if (req.method === "GET" && pathname === "/emojis") {
    return sendJson(res, 200, {
      guildId: GUILD_ID,
      count: guildByName.size,
      emojis: Object.fromEntries(guildByName.entries()),
    });
  }

  if (req.method === "POST" && pathname === "/emoji") {
    if (isRateLimited(String(ip))) {
      return sendJson(res, 429, { error: "Too many requests" });
    }

    if (API_SECRET) {
      const provided = String(req.headers["x-api-key"] || "").trim();
      if (provided !== API_SECRET) {
        return sendJson(res, 401, { error: "Invalid API key" });
      }
    }

    try {
      const body = await readJsonBody(req);
      const result = await getOrUploadEmoji(body);
      return sendJson(res, 200, result);
    } catch (err) {
      console.warn(`[emoji] Error: ${err.message}`);
      return sendJson(res, 400, { error: err.message });
    }
  }

  return sendJson(res, 404, { error: "Not found" });
});

loadCache();
syncGuildEmojis().finally(() => {
  server.listen(PORT, "0.0.0.0", () => {
    console.log(`[ready] Fluxer Emoji Bot (by ItsZoomi) listening on 0.0.0.0:${PORT}`);
  });
});
