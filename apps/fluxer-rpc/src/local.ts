import { existsSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { env } from "./env";

export type LocalActivityKind =
  | "playing"
  | "coding"
  | "music"
  | "roblox"
  | "discord"
  | "browsing"
  | "youtube";

export interface LocalActivity {
  kind: LocalActivityKind;
  name?: string | null;
  title?: string | null;
  artist?: string | null;
  album?: string | null;
  sourceApp?: string | null;
  startedAt?: string | null;
  durationSeconds?: number | null;

  // roblox
  creator?: string | null;
  players?: number | null;
  account?: string | null;
  universeId?: number | null;
  placeId?: number | null;
  imageUrl?: string | null;
  emojiId?: string | null;

  // discord rich presence
  appId?: string | null;
  details?: string | null;
  state?: string | null;
}

export interface LocalPresence {
  updatedAt?: string | null;
  fluxerOpen?: boolean;
  activities: LocalActivity[];
}

let cached: LocalPresence | null = null;
let cachedKey = "";

function isLocalActivity(value: unknown): value is LocalActivity {
  if (!value || typeof value !== "object") return false;
  const kind = (value as LocalActivity).kind;
  return (
    kind === "playing" ||
    kind === "coding" ||
    kind === "music" ||
    kind === "roblox" ||
    kind === "discord" ||
    kind === "browsing" ||
    kind === "youtube"
  );
}

/**
 * Reads the presence snapshot written by fluxer-presence-detector.
 *
 * The file is re-read whenever it changes on disk; parsing happens at most once per
 * change so the 1 second update loop stays cheap.
 */
function resolveLocalActivitiesPath(): string | null {
  let raw = env.LOCAL_ACTIVITIES_FILE?.trim();
  if (raw) {
    if (process.env.LOCALAPPDATA) {
      raw = raw.replace(/%LOCALAPPDATA%/gi, process.env.LOCALAPPDATA);
    }
    return raw;
  }

  if (process.env.LOCALAPPDATA) {
    return join(process.env.LOCALAPPDATA, "fluxer-rpc", "local-activities.json");
  }

  return null;
}

export function getLocalActivities(): LocalPresence | null {
  const path = resolveLocalActivitiesPath();
  if (!path) return null;

  try {
    if (!existsSync(path)) return null;

    const stats = statSync(path);
    const key = `${stats.mtimeMs}:${stats.size}`;
    if (key === cachedKey) return cached;

    const parsed = JSON.parse(readFileSync(path, "utf8")) as LocalPresence;
    if (!parsed || !Array.isArray(parsed.activities)) return null;

    const activities = parsed.activities.filter(isLocalActivity);
    cached = {
      updatedAt: parsed.updatedAt ?? null,
      fluxerOpen: typeof parsed.fluxerOpen === "boolean" ? parsed.fluxerOpen : undefined,
      activities,
    };
    cachedKey = key;

    return cached;
  } catch {
    // A half written file is expected while the detector is rewriting it - keep the
    // previous snapshot instead of dropping the presence.
    return cached;
  }
}
