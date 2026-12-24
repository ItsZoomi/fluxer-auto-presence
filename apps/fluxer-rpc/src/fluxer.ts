import { existsSync, mkdirSync, readFileSync, unlinkSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import ky from "ky";
import { env } from "./env";
import { hexToTerminal, Logger } from "./logger";
import { presencePayloadToString } from "./presence";
import { snowflakeSchema } from "./env-schema";

export const savedStatusPath = join(
  process.env.LOCALAPPDATA ?? ".",
  "fluxer-rpc",
  "saved-status.json",
);

export type SavedFluxerStatus = {
  status: "online" | "idle" | "dnd" | "invisible";
  custom_status: {
    text?: string | null;
    emoji_name?: string | null;
    emoji_id?: string | null;
  } | null;
};

export type GatewayPresenceUpdateData = {
  since?: number | null;
  activities?: Array<{
    name: string;
    type: number;
    url?: string | null;
  }>;
  custom_status?: {
    text?: string | null;
    emoji_name?: string | null;
    emoji_id?: string | null;
  } | null;
  status: "online" | "idle" | "dnd" | "invisible";
  afk?: boolean;
};

interface FluxerError {
  code: string;
  message: string;
  errors: {
    path: string;
    message: string;
    code: string;
  }[];
}

function headers(origin: string) {
  return {
    Authorization: env.TOKEN,
    "Content-Type": "application/json",
    Origin: origin,
    "User-Agent":
      "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.7444.235 Safari/537.36",
  };
}

const SETTINGS_ENDPOINT = "users/@me/settings";

async function getInstanceUrls(instanceUrl: string) {
  const startTime = Date.now();
  logger.dim(`Fetching instance configuration... (${new URL(instanceUrl).hostname})`);

  const resp = await fetch(instanceUrl + "/.well-known/fluxer", {
    redirect: "follow",
  }).catch(() => null);
  if (!resp || !resp.ok) {
    logger.error(`Couldn't fetch this instance's configuration. ${resp?.status ?? ""}`);
    process.exit(1);
  }

  const json = (await resp.json()) as any;
  const apiUrl = json?.endpoints?.api_client ?? null;
  const appUrl = json?.endpoints?.webapp ?? null;
  if (!apiUrl || typeof apiUrl !== "string") {
    logger.error("Couldn't find this instance's API url.");
    process.exit(1);
  }

  logger.dim(`Instance API: ${apiUrl} (${Math.floor(Date.now() - startTime)}ms)`);
  return { apiUrl, appUrl };
}

const logger = new Logger(`${hexToTerminal("#413cdd")}[fluxer api]${Logger.resetColor}`);

const instanceUrls = await getInstanceUrls(env.INSTANCE_URL);

const rest = ky.create({
  prefix: instanceUrls.apiUrl + "/v1",
  headers: headers(instanceUrls.appUrl),
});

function isSnowflake(str: string) {
  return snowflakeSchema.safeParse(str).success;
}

export async function sendPresenceUpdate(load: GatewayPresenceUpdateData) {
  try {
    if ((load.status as any) === "offline") {
      load.status = "invisible";
    }

    if (load.custom_status && isSnowflake(load.custom_status.emoji_name ?? "")) {
      load.custom_status.emoji_id = load.custom_status.emoji_name;
      delete load.custom_status.emoji_name;
    }

    const res = await rest.patch(SETTINGS_ENDPOINT, {
      json: load,
      throwHttpErrors: false,
    });

    if (!res.ok) {
      const err = (await res.json().catch(() => null)) as FluxerError | null;

      if (err?.errors?.find((e) => e.code === "PREMIUM_REQUIRED_FOR_CUSTOM_EMOJI")) {
        if (load.custom_status?.emoji_id) {
          logger.warn(
            "Custom emojis require Fluxer Plutonium; falling back to standard emoji.",
          );
          const fallback: GatewayPresenceUpdateData = {
            ...load,
            custom_status: {
              text: load.custom_status.text,
              emoji_name: "🎮",
            },
          };
          const retry = await rest.patch(SETTINGS_ENDPOINT, {
            json: fallback,
            throwHttpErrors: false,
          });
          if (retry.ok) {
            logger.info("updated presence to", presencePayloadToString(fallback));
            return;
          }
        }
      }

      logger.error("http error sending presence update:", err ?? `${res.status} ${res.statusText}`);
      return;
    }

    logger.info("updated presence to", presencePayloadToString(load));
  } catch (e) {
    logger.error("error sending presence update:", e);
  }
}

function saveInitialStatus(settingsJson: any) {
  if (!env.RESTORE_STATUS_ON_EXIT && !env.RESTORE_ON_FLUXER_CLOSE) return;
  try {
    // Keep any existing saved status from an unclean exit/power loss so we never
    // overwrite the user's real pre-RPC status with an RPC status.
    if (existsSync(savedStatusPath)) {
      logger.dim("preserving previously saved Fluxer status snapshot");
      return;
    }

    const rawStatus = settingsJson?.status;
    const status: SavedFluxerStatus["status"] =
      rawStatus === "online" ||
      rawStatus === "idle" ||
      rawStatus === "dnd" ||
      rawStatus === "invisible"
        ? rawStatus
        : "online";

    let customStatus: SavedFluxerStatus["custom_status"] = null;
    if (settingsJson?.custom_status && typeof settingsJson.custom_status === "object") {
      const cs = settingsJson.custom_status;
      const cleaned: NonNullable<SavedFluxerStatus["custom_status"]> = {};
      if (typeof cs.text === "string" && cs.text.length > 0) cleaned.text = cs.text;
      if (typeof cs.emoji_id === "string" && cs.emoji_id.length > 0) {
        cleaned.emoji_id = cs.emoji_id;
      } else if (typeof cs.emoji_name === "string" && cs.emoji_name.length > 0) {
        cleaned.emoji_name = cs.emoji_name;
      }
      if (Object.keys(cleaned).length > 0) customStatus = cleaned;
    }

    const snapshot: SavedFluxerStatus = { status, custom_status: customStatus };
    mkdirSync(dirname(savedStatusPath), { recursive: true });
    writeFileSync(savedStatusPath, JSON.stringify(snapshot), "utf8");
    logger.info(
      `saved original Fluxer status (${snapshot.status}${snapshot.custom_status?.text ? ` / "${snapshot.custom_status.text}"` : ""})`,
    );
  } catch (e) {
    logger.warn("failed to save initial status:", e);
  }
}

export async function restoreSavedStatus(clearFile = true): Promise<boolean> {
  try {
    if (!existsSync(savedStatusPath)) return false;
    const raw = readFileSync(savedStatusPath, "utf8");
    const saved = JSON.parse(raw) as SavedFluxerStatus;
    const res = await rest.patch(SETTINGS_ENDPOINT, {
      json: {
        status: saved.status ?? "online",
        custom_status: saved.custom_status ?? null,
      },
      throwHttpErrors: false,
    });
    if (res.ok) {
      logger.info(
        `restored original Fluxer status (${saved.status}${saved.custom_status?.text ? ` / "${saved.custom_status.text}"` : ""})`,
      );
      if (clearFile) {
        try {
          unlinkSync(savedStatusPath);
        } catch {}
      }
      return true;
    }
    logger.warn(`failed to restore original status: HTTP ${res.status}`);
    return false;
  } catch (e) {
    logger.warn("error restoring original status:", e);
    return false;
  }
}

export async function checkToken() {
  const res = await rest.get(SETTINGS_ENDPOINT, { throwHttpErrors: false });

  if (!res.ok) {
    logger.error("invalid token! (or can't connect to fluxer)");
    logger.error(`${res.status} ${res.statusText} - ${await res.text()}`);
    process.exit(1);
  }

  try {
    const settingsJson = await res.json();
    saveInitialStatus(settingsJson);
  } catch {
    // Non-fatal if settings body wasn't JSON
  }
}
