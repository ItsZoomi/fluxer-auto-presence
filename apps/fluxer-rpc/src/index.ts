import { existsSync, unlinkSync } from "node:fs";
import { join } from "node:path";
import { listenToLanyard, getDiscordPresence, onLanyardUpdate } from "./lanyard";
import { env, isLastFmEnabled } from "./env";
import { append, useTemplate, parenthesize, timePassedToString } from "./utils";
import { killTray, registerExitHandler } from "./tray";
import { checkToken, restoreSavedStatus, type GatewayPresenceUpdateData } from "./fluxer";
import { getLastFmNowPlaying, onLastFmUpdate, updateLastFmNowPlaying } from "./lastfm";
import { logger, resetPresenceCache, setPresence } from "./presence";
import { getLocalActivities, type LocalPresence } from "./local";
import { isPaused } from "./pause";
import type { MultipleActivityType } from "./env-schema";

const stopSignalPath = join(process.env.LOCALAPPDATA ?? ".", "fluxer-rpc", ".stop-rpc");
let fluxerClosedSince: number | null = null;
let restoredForFluxerClose = false;
let exiting = false;

async function gracefulExit(reason: string) {
  if (exiting) return;
  exiting = true;
  logger.info(`shutting down (${reason})...`);
  try {
    if (env.RESTORE_STATUS_ON_EXIT) {
      await restoreSavedStatus(true);
    }
  } catch {}
  killTray();
  process.exit(0);
}

registerExitHandler(() => gracefulExit("tray exit"));
process.on("SIGINT", () => void gracefulExit("SIGINT"));
process.on("SIGTERM", () => void gracefulExit("SIGTERM"));
process.on("SIGBREAK", () => void gracefulExit("SIGBREAK"));

type PossibleStatus = {
  priority: number;
  presence: GatewayPresenceUpdateData;
  ignoreWhenCounting?: boolean;
};

enum ActivityType {
  Playing = 0,
  Streaming = 1,
  ListeningTo = 2,
  Watching = 3,
  Custom = 4,
  Competing = 5,
  HangStatus = 6 /* zero idea what this is, its listed here https://discord.com/developers/docs/social-sdk/namespacediscordpp.html#a6c76a8cbbc9270f025fd6854d5558660 */,
}

const ACTIVITY_EMOJIS: Record<ActivityType, string> = {
  [ActivityType.Playing]: env.PLAYING_EMOJI,
  [ActivityType.Streaming]: env.PLAYING_EMOJI,
  [ActivityType.ListeningTo]: env.MUSIC_EMOJI,
  [ActivityType.Watching]: env.WATCHING_EMOJI,
  [ActivityType.Custom]: env.PLAYING_EMOJI,
  [ActivityType.Competing]: env.PLAYING_EMOJI,
  [ActivityType.HangStatus]: env.PLAYING_EMOJI,
};

const MAX_LENGTH = 128;

function trimTo(str: string, len: number) {
  return str.length > len ? str.slice(0, len - 3) + "..." : str;
}

/**
 * A fluxer custom emoji is referenced by its snowflake id. The api turns that id into
 * a real emoji, but the id itself must never end up in the status text.
 */
function isSnowflakeId(value: string | null | undefined): boolean {
  return typeof value === "string" && /^\d{15,25}$/.test(value.trim());
}

/** An emoji that may be printed inline next to the text of an activity. */
function inlineEmoji(emojiName: string | null | undefined): string | null {
  if (!emojiName) return null;
  if (isSnowflakeId(emojiName)) return null;
  return emojiName;
}

/**
 * The extra parts that get appended to the status text, in the order they should
 * appear. Every entry is appended as a whole - a part that does not fit into
 * MAX_LENGTH is dropped instead of being cut in half.
 */
function calculateMultipleActivityParts(statuses: PossibleStatus[]): string[] {
  const allActivities = statuses.filter((e) => !e.ignoreWhenCounting);
  const activityCount = allActivities.length;

  if (activityCount <= 1 || !env.SHOW_MULTIPLE_ACTIVITIES) return [];

  const allActivitiesExceptTheOneChosen = statuses
    .slice(1)
    .filter((e) => !e.ignoreWhenCounting);

  const uniqueEmojis = Array.from(
    new Set(
      allActivitiesExceptTheOneChosen.map((e) => e.presence.custom_status?.emoji_name),
    ),
  ).filter((e) => e !== undefined && e !== null);

  const allStylesOfMoreActivityThing: Record<MultipleActivityType, string[]> = {
    plusCount: [`(+${activityCount - 1})`],
    plusEmoji: [`(+${uniqueEmojis.join("")})`],
    emoji: [`(${uniqueEmojis.join("")})`],
    text: allActivitiesExceptTheOneChosen
      .map((e) =>
        [
          inlineEmoji(e.presence.custom_status?.emoji_name),
          e.presence.custom_status?.text,
        ]
          .filter(Boolean)
          .join(" ")
          .trim(),
      )
      .filter((t) => t.length > 0),
    none: [],
  };

  return allStylesOfMoreActivityThing[env.MULTIPLE_ACTIVITIES_STYLE];
}

/**
 * Turns the snapshot produced by fluxer-presence-detector into presence entries.
 * These work completely independently of discord/lanyard, so games, coding apps and music
 * that are detected on the machine are always shown.
 */
function buildLocalStatuses(local: LocalPresence): PossibleStatus[] {
  const statuses: PossibleStatus[] = [];

  // Games that are already shown by their own activity. A discord app that mirrors
  // one of them (for example "RoGold Ultimate App" reporting the roblox game you are
  // in) only repeats what the roblox line already says, so it is dropped.
  const robloxGameNames = local.activities
    .filter((activity) => activity.kind === "roblox")
    .map((activity) => (activity.name ?? "").trim())
    .filter((name) => name.length > 0);

  // An editor/chat window is basically always open, so it would sit at the end of
  // every game status. It only gets shown when nothing else is going on.
  const otherActivityPresent = local.activities.some(
    (activity) =>
      activity.kind === "roblox" ||
      activity.kind === "playing" ||
      activity.kind === "discord" ||
      activity.kind === "music" ||
      activity.kind === "youtube",
  );

  // Browsing is suppressed when watching YouTube or playing a game/Roblox/Discord RPC.
  const suppressBrowsing = local.activities.some(
    (activity) =>
      activity.kind === "roblox" ||
      activity.kind === "playing" ||
      activity.kind === "discord" ||
      activity.kind === "youtube",
  );

  for (const activity of local.activities) {
    const startedAt = activity.startedAt ? new Date(activity.startedAt) : null;
    const startedAtMs = startedAt && !Number.isNaN(startedAt.getTime()) ? startedAt.getTime() : null;

    if (activity.kind === "music") {
      const song = (activity.title ?? "").trim();
      if (!song) continue;

      const artist = (activity.artist ?? "").trim();
      const duration = activity.durationSeconds ?? null;

      let timeString: string | null = null;
      if (env.SHOW_MUSIC_TIME && startedAtMs !== null && duration && duration > 0) {
        const totalMs = duration * 1000;
        const elapsedMs = Math.min(Math.max(Date.now() - startedAtMs, 0), totalMs);
        timeString = `(${timePassedToString(elapsedMs)}/${timePassedToString(totalMs)})`;
      }

      const musicText = artist
        ? useTemplate(env.MUSIC_TEXT, { artist, song })
        : useTemplate(env.MUSIC_TEXT, { artist: "", song }).replace(/^\s*-\s*/, "");

      statuses.push({
        priority: env.MUSIC_PRIORITY,
        presence: {
          status: env.MUSIC_STATUS,
          custom_status: {
            text: append(musicText, timeString),
            emoji_name: env.MUSIC_EMOJI,
          },
        },
      });

      continue;
    }

    const timePassedStr =
      env.SHOW_ACTIVITY_TIME && startedAtMs !== null
        ? parenthesize(timePassedToString(Date.now() - startedAtMs))
        : null;

    if (activity.kind === "roblox") {
      const name = (activity.name ?? "").trim();
      if (!name) continue;

      const resolvedAccount = env.SHOW_ROBLOX_USERNAME
        ? (env.ROBLOX_USERNAME.trim() || (activity.account ?? "").trim())
        : "";

      let text: string;
      let emoji: string;

      if (env.HIDE_ROBLOX_GAME) {
        text = resolvedAccount ? `Playing Roblox · as ${resolvedAccount}` : "Playing Roblox";
        emoji = env.ROBLOX_EMOJI;
      } else {
        const players = activity.players ?? 0;
        text = useTemplate(env.ROBLOX_TEXT, {
          name,
          creator: activity.creator ?? "Unknown",
          players: players.toLocaleString("en-US"),
          account: resolvedAccount,
          placeId: String(activity.placeId ?? ""),
        })
          .replace(/\s*·\s*as\s*$/i, "")
          .trim();
        emoji = activity.emojiId ?? env.ROBLOX_EMOJI;
      }

      statuses.push({
        priority: env.ROBLOX_PRIORITY,
        presence: {
          status: env.ACTIVITY_STATUS,
          custom_status: {
            text: append(text, timePassedStr),
            // A snowflake is turned into a fluxer custom emoji by the api client.
            emoji_name: emoji,
          },
        },
      });

      continue;
    }

    if (activity.kind === "discord") {
      const appName = (activity.name ?? "").trim();
      if (!appName) continue;

      const title = (activity.title ?? "").trim();

      // Same game as the roblox activity -> the roblox line already says it.
      const described = [activity.name, activity.title, activity.details, activity.state]
        .filter(Boolean)
        .join(" ")
        .toLowerCase();
      if (robloxGameNames.some((game) => described.includes(game.toLowerCase()))) continue;

      const text = useTemplate(env.DISCORD_TEXT, {
        app: appName,
        name: appName,
        title,
        details: (activity.details ?? "").trim(),
        state: (activity.state ?? "").trim(),
      })
        // A presence without a line of its own leaves a dangling separator behind.
        .replace(/\s*·\s*$/, "")
        .trim();

      if (!text) continue;

      statuses.push({
        priority: env.DISCORD_PRIORITY,
        presence: {
          status: env.ACTIVITY_STATUS,
          custom_status: {
            text: append(text, timePassedStr),
            // A snowflake is turned into a fluxer custom emoji by the api client.
            emoji_name: activity.emojiId ?? env.DISCORD_EMOJI,
          },
        },
      });

      continue;
    }

    if (activity.kind === "youtube") {
      const title = (activity.title ?? "").trim();
      if (!title) continue;

      const channel = (activity.artist ?? "").trim();
      const browser = (activity.name ?? activity.sourceApp ?? "").trim();
      const duration = activity.durationSeconds ?? null;

      let timeString: string | null = null;
      if (env.SHOW_MUSIC_TIME && startedAtMs !== null && duration && duration > 0) {
        const totalMs = duration * 1000;
        const elapsedMs = Math.min(Math.max(Date.now() - startedAtMs, 0), totalMs);
        timeString = `(${timePassedToString(elapsedMs)}/${timePassedToString(totalMs)})`;
      } else if (timePassedStr) {
        timeString = timePassedStr;
      }

      const ytText = useTemplate(env.YOUTUBE_TEXT, {
        title,
        channel,
        artist: channel,
        browser,
        name: browser,
      }).trim();

      if (!ytText) continue;

      statuses.push({
        priority: env.YOUTUBE_PRIORITY,
        presence: {
          status: env.ACTIVITY_STATUS,
          custom_status: {
            text: append(ytText, timeString),
            emoji_name: env.YOUTUBE_EMOJI,
          },
        },
      });

      continue;
    }

    if (activity.kind === "browsing") {
      const name = (activity.name ?? "").trim();
      if (!name) continue;
      if (suppressBrowsing) continue;

      statuses.push({
        priority: env.BROWSING_PRIORITY,
        presence: {
          status: env.ACTIVITY_STATUS,
          custom_status: {
            text: append(
              useTemplate(env.BROWSING_TEXT, { name, browser: name }),
              timePassedStr,
            ),
            emoji_name: env.BROWSING_EMOJI,
          },
        },
      });

      continue;
    }

    if (activity.kind === "coding") {
      const name = (activity.name ?? "").trim();
      if (!name) continue;
      if (otherActivityPresent) continue;

      statuses.push({
        priority: env.CODING_PRIORITY,
        presence: {
          status: env.ACTIVITY_STATUS,
          custom_status: {
            text: append(
              useTemplate(env.LOCAL_CODING_TEXT, { name, app: name, action: "Coding" }),
              timePassedStr,
            ),
            emoji_name: env.CODING_EMOJI,
          },
        },
      });

      continue;
    }

    const name = (activity.name ?? "").trim();
    if (!name) continue;

    const isSteamGame =
      typeof activity.sourceApp === "string" &&
      activity.sourceApp.toLowerCase() === "steam";
    const displayGameName = env.HIDE_STEAM_GAME && isSteamGame ? "Steam" : name;
    const gameUser = env.GAME_USERNAME.trim();

    let playingText = useTemplate(env.PLAYING_TEXT, {
      name: displayGameName,
      details: "",
      state: "",
      action: "Playing",
      username: gameUser,
    }).trim();

    if (gameUser && !env.PLAYING_TEXT.includes("{{username}}")) {
      playingText = `${playingText} · as ${gameUser}`;
    }

    statuses.push({
      priority: env.PLAYING_PRIORITY,
      presence: {
        status: env.ACTIVITY_STATUS,
        custom_status: {
          text: append(playingText, timePassedStr),
          emoji_name: env.PLAYING_EMOJI,
        },
      },
    });
  }

  return statuses;
}

async function update() {
  try {
    if (exiting) return;

    // Graceful stop requested by FluxerRpcManager GUI
    if (existsSync(stopSignalPath)) {
      try {
        unlinkSync(stopSignalPath);
      } catch {}
      await gracefulExit("manager stop");
      return;
    }

    // While paused, nothing is pushed - the phone version of the app writes the presence.
    if (isPaused()) return;

    const [discord, lastfmInfo] = [getDiscordPresence(), getLastFmNowPlaying()];

    const statuses: PossibleStatus[] = [];

    const local = getLocalActivities();

    // Auto-restore original status when Fluxer (desktop app + browser tab) is closed
    if (env.RESTORE_ON_FLUXER_CLOSE && local && local.fluxerOpen === false) {
      if (fluxerClosedSince === null) {
        fluxerClosedSince = Date.now();
      }
      if (Date.now() - fluxerClosedSince >= 5000) {
        if (!restoredForFluxerClose) {
          restoredForFluxerClose = true;
          logger.info("Fluxer is closed — restoring previous status until Fluxer reopens");
          await restoreSavedStatus(false);
        }
        return;
      }
    } else if (local && local.fluxerOpen === true) {
      fluxerClosedSince = null;
      if (restoredForFluxerClose) {
        restoredForFluxerClose = false;
        resetPresenceCache();
        logger.info("Fluxer reopened — resuming live presence");
      }
    }

    if (local) {
      statuses.push(...buildLocalStatuses(local));
    }

    if (discord && discord.isOnline) {
      const musicInfo = discord.spotifyInfo
        ? {
            song: discord.spotifyInfo.songName,
            artist: discord.spotifyInfo.artistName,
            start: discord.spotifyInfo.start,
            end: discord.spotifyInfo.end,
          }
        : env.CHECK_LASTFM_WHEN_ONLINE && lastfmInfo
          ? {
              song: lastfmInfo.songName,
              artist: lastfmInfo.artistName,
            }
          : null;

      if (musicInfo) {
        const timeString = (() => {
          if (!musicInfo.start || !musicInfo.end) return null;
          const start = new Date(musicInfo.start);
          const end = new Date(musicInfo.end);
          const currentTimePassed = end.getTime() - start.getTime();
          const endTimePassed = end.getTime() - new Date().getTime();
          const timePassed = currentTimePassed - endTimePassed;
          const stimePassedStr = timePassedToString(timePassed);
          const timePassedStr = timePassedToString(currentTimePassed);

          return env.SHOW_MUSIC_TIME && `(${stimePassedStr}/${timePassedStr})`;
        })();

        statuses.push({
          priority: env.MUSIC_PRIORITY,
          presence: {
            status: env.MIRROR_STATUS_FROM_DISCORD ? discord.status : env.MUSIC_STATUS,
            custom_status: {
              text: append(
                useTemplate(env.MUSIC_TEXT, {
                  artist: musicInfo.artist,
                  song: musicInfo.song,
                }),
                timeString,
              ),
              emoji_name: env.MUSIC_EMOJI,
            },
          },
        });
      }

      for (const other of discord.other) {
        const isCoding = env.CODING_APPS.includes(other.name.toLowerCase());
        const startTime = other.timestamps?.start
          ? new Date(other.timestamps.start)
          : null;
        const now = new Date();
        const timePassed = startTime ? now.getTime() - startTime.getTime() : 0;
        const timePassedStr =
          env.SHOW_ACTIVITY_TIME &&
          startTime &&
          parenthesize(timePassedToString(timePassed));

        const text = isCoding
          ? append(env.CODING_TEXT, timePassedStr)
          : append(
              useTemplate(env.PLAYING_TEXT, {
                name: other.name,
                details: other.details || "",
                state: other.state || "",
                action: other.typeName,
              }),
              timePassedStr,
            );

        const emoji = isCoding
          ? env.CODING_EMOJI
          : (ACTIVITY_EMOJIS[other.type as ActivityType] ?? env.PLAYING_EMOJI);
        const priority = isCoding ? env.CODING_PRIORITY : env.PLAYING_PRIORITY;

        statuses.push({
          priority,
          presence: {
            status: env.MIRROR_STATUS_FROM_DISCORD ? discord.status : env.ACTIVITY_STATUS,
            custom_status: {
              text,
              emoji_name: emoji,
            },
          },
        });
      }

      statuses.push({
        priority: Infinity,
        ignoreWhenCounting: true,
        presence: {
          status: env.MIRROR_STATUS_FROM_DISCORD ? discord.status : env.ONLINE_STATUS,
          custom_status: env.ENABLE_DEFAULT_STATUS
            ? {
                text: env.DEFAULT_STATUS_TEXT,
                emoji_name: env.DEFAULT_STATUS_EMOJI,
              }
            : null,
        },
      });
    } else {
      if (lastfmInfo) {
        statuses.push({
          priority: env.MUSIC_PRIORITY,
          presence: {
            status: env.OFFLINE_MUSIC_STATUS,
            custom_status: {
              text: useTemplate(env.MUSIC_TEXT, {
                artist: lastfmInfo.artistName,
                song: lastfmInfo.songName,
              }),
              emoji_name: env.MUSIC_EMOJI,
            },
          },
        });
      }

      statuses.push({
        ignoreWhenCounting: true,
        priority: Infinity,
        presence: {
          status:
            env.MIRROR_STATUS_FROM_DISCORD && discord
              ? discord.status
              : env.OFFLINE_ACTIVITY_STATUS,
          custom_status: env.ENABLE_DEFAULT_STATUS
            ? {
                text: env.DEFAULT_STATUS_TEXT,
                emoji_name: env.DEFAULT_STATUS_EMOJI,
              }
            : null,
        },
      });
    }

    statuses.sort((a, b) => a.priority - b.priority);
    const chosenOne = statuses[0];

    if (!chosenOne) {
      logger.dim("no status to show");
      return;
    }

    if (chosenOne.presence.custom_status?.text) {
      const base = chosenOne.presence.custom_status.text.trim();
      const parts = calculateMultipleActivityParts(statuses);

      const separator =
        env.SHOW_MULTIPLE_ACTIVITIES && env.MULTIPLE_ACTIVITIES_STYLE === "text" ? " · " : " ";

      let text = trimTo(base, MAX_LENGTH);
      for (const part of parts) {
        const candidate = `${text}${separator}${part}`;
        // A part that does not fit is dropped as a whole - the text is never cut
        // in the middle of a word.
        if (candidate.length > MAX_LENGTH) break;
        text = candidate;
      }

      chosenOne.presence.custom_status.text = text;
    }

    setPresence(chosenOne.presence);
  } catch (e) {
    logger.error("update error:", e);
  }
}

function ready() {
  if (env.DISCORD_ID) {
    listenToLanyard(env.DISCORD_ID);
  } else {
    logger.dim(
      "no DISCORD_ID configured - showing locally detected games, coding apps and music only",
    );
  }

  if (isLastFmEnabled()) {
    setInterval(updateLastFmNowPlaying, env.LASTFM_UPDATE_INTERVAL_SECONDS * 1000);
    onLastFmUpdate(update);
  }

  onLanyardUpdate(update);
  setInterval(update, env.TIMER_UPDATE_INTERVAL_SECONDS * 1000);
}

if (existsSync(stopSignalPath)) {
  try {
    unlinkSync(stopSignalPath);
  } catch {}
}

process.on("uncaughtException", (err) => {
  logger.error("uncaughtException:", err?.stack ?? String(err));
});

process.on("unhandledRejection", (reason) => {
  logger.error("unhandledRejection:", reason instanceof Error ? reason.stack : String(reason));
});

checkToken()
  .then(ready)
  .catch((err) => {
    logger.error("startup failed:", err instanceof Error ? err.stack : String(err));
    process.exit(1);
  });
