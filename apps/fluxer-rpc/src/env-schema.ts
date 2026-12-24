import z from "zod";

export const statusSchema = z.enum(["online", "idle", "dnd", "invisible"]);

export const multipleActivityStyles = z.object({
  plusCount: z.string().describe("(+1)"),
  plusEmoji: z.string().describe("(+🎧)"),
  emoji: z.string().describe("(🎧)"),
  text: z.string().describe("· 🎮 Playing GAME"),
  none: z.string().describe(""),
});

const multipleActivityHelpString = `allowed: ${Object.keys(multipleActivityStyles.shape)
  .map((e) => `"${e}"`)
  .join(", ")}
#  plusEmoji - 🎮 Playing GAME (15:00) (+🎧)
#  emoji - 🎮 Playing GAME (15:00) (🎧)
#  plusCount - 🎮 Playing GAME (15:00) (+1)
#  text - 🎮 Playing GAME (15:00) · 🎧 Artist - Song
`;

type MultipleActivityStyles = z.infer<typeof multipleActivityStyles>;
export type MultipleActivityType = keyof MultipleActivityStyles;

export const snowflakeSchema = z.string().regex(/^\d{17,20}$/);

export const fluxerEmojiSchema = z.union([z.emoji(), snowflakeSchema]);

export const ENV_VAR_GROUPS: Record<string, string[]> = {
  required: ["TOKEN"],

  "discord (optional, only needed to mirror discord rich presence)": ["DISCORD_ID"],

  "local detection (fluxer-presence-detector)": [
    "LOCAL_ACTIVITIES_FILE",
    "LOCAL_CODING_TEXT",
    "BROWSING_TEXT",
    "BROWSING_EMOJI",
    "BROWSING_PRIORITY",
    "YOUTUBE_TEXT",
    "YOUTUBE_EMOJI",
    "YOUTUBE_PRIORITY",
    "ROBLOX_TEXT",
    "ROBLOX_EMOJI",
    "ROBLOX_PRIORITY",
    "DISCORD_TEXT",
    "DISCORD_EMOJI",
    "DISCORD_PRIORITY",
  ],

  instance: ["INSTANCE_URL"],

  "lanyard (for self-hosted instances)": ["LANYARD_SOCKET"],

  "last.fm (only used when offline on discord) *": [
    "CHECK_LASTFM_WHEN_ONLINE",
    "LASTFM_USER",
    "LASTFM_KEY",
    "LASTFM_UPDATE_INTERVAL_SECONDS",
  ],

  "default status": [
    "ENABLE_DEFAULT_STATUS",
    "DEFAULT_STATUS_TEXT",
    "DEFAULT_STATUS_EMOJI",
  ],

  music: ["MUSIC_TEXT", "MUSIC_EMOJI", "SHOW_MUSIC_TIME"],

  coding: ["CODING_TEXT", "CODING_EMOJI", "CODING_APPS"],

  playing: ["PLAYING_TEXT", "PLAYING_EMOJI"],

  "priorities (lower is more important)": [
    "MUSIC_PRIORITY",
    "CODING_PRIORITY",
    "PLAYING_PRIORITY",
  ],

  "multiple activities": ["SHOW_MULTIPLE_ACTIVITIES", "MULTIPLE_ACTIVITIES_STYLE"],

  [`statuses (allowed: ${statusSchema.options.join(", ")})`]: [
    "MIRROR_STATUS_FROM_DISCORD",
    "ONLINE_STATUS",
    "ACTIVITY_STATUS",
    "MUSIC_STATUS",
    "OFFLINE_MUSIC_STATUS",
    "OFFLINE_ACTIVITY_STATUS",
  ],

  settings: [
    "SHOW_ACTIVITY_TIME",
    "TIMER_UPDATE_INTERVAL_SECONDS",
    "ROUND_TO_SECONDS",
    "PAUSED",
    "RESTORE_STATUS_ON_EXIT",
    "RESTORE_ON_FLUXER_CLOSE",
    "HIDE_ROBLOX_GAME",
    "HIDE_STEAM_GAME",
    "GAME_USERNAME",
    "ROBLOX_USERNAME",
    "SHOW_ROBLOX_USERNAME",
  ],
};

export const envSchema = {
  TOKEN: z.string(),
  DISCORD_ID: z
    .string()
    .optional()
    .describe(
      "your discord user id - optional, only needed if you want to mirror discord rich presence through lanyard",
    ),
  INSTANCE_URL: z
    .url()
    .default("https://fluxer.com")
    .transform((a) => a.replace(/\/+$/, "")),

  LANYARD_SOCKET: z
    .url({ protocol: /^wss?$/ })
    .optional()
    .default("wss://api.lanyard.rest/socket")
    .describe("if empty, will use the official instance"),

  CHECK_LASTFM_WHEN_ONLINE: z
    .stringbool()
    .optional()
    .default(false)
    .describe(
      "* this makes it so that it fetches last.fm even if online (might want to use this if your player doesn't have rich presence)",
    ),

  LASTFM_USER: z.string().optional(),

  LASTFM_KEY: z.string().optional(),

  RUN_MODE: z
    .enum(["windows_exe", "docker", "bun"])
    .optional()
    .default("bun")
    .describe("runtime environment (do not override this)"),

  ENABLE_DEFAULT_STATUS: z
    .stringbool()
    .optional()
    .default(true)
    .describe("if false, disables the default status"),

  DEFAULT_STATUS_TEXT: z.string().optional().default("hiii"),
  DEFAULT_STATUS_EMOJI: z.string().optional().default("🐬"),

  MUSIC_TEXT: z.string().optional().default("{{artist}} - {{song}}"),
  MUSIC_EMOJI: fluxerEmojiSchema.optional().default("🎧"),
  MUSIC_APPS: z
    .string()
    .optional()
    .describe(
      "other apps to count as music status (other than spotify) - UNUSED - DEPRECATED",
    ),
  MUSIC_PRIORITY: z.coerce.number().optional().default(0),

  CODING_TEXT: z.string().optional().default("Coding!"),
  CODING_EMOJI: fluxerEmojiSchema.optional().default("💻"),
  CODING_APPS: z
    .string()
    .optional()
    .default("visual studio code,intellij idea,intellij idea community,vscodium,zed")
    .transform((str) => str.split(",").map((e) => e.trim().toLowerCase()))
    .describe("apps to count as coding status"),
  CODING_PRIORITY: z.coerce.number().optional().default(2),

  PLAYING_TEXT: z.string().optional().default("{{action}} {{name}}"),
  PLAYING_EMOJI: fluxerEmojiSchema.optional().default("🎮"),
  PLAYING_PRIORITY: z.coerce.number().optional().default(1),

  SHOW_MUSIC_TIME: z.stringbool().optional().default(false),
  SHOW_ACTIVITY_TIME: z
    .stringbool()
    .optional()
    .default(true)
    .describe('"activity" means coding OR playing OR literally anything else'),

  ONLINE_STATUS: statusSchema
    .optional()
    .default("online")
    .describe("shown when online and idle"),

  ACTIVITY_STATUS: statusSchema
    .optional()
    .default("online")
    .describe("shown when online and playing"),

  MUSIC_STATUS: statusSchema
    .optional()
    .default("online")
    .describe("shown when listening to spotify/feishin"),

  OFFLINE_MUSIC_STATUS: statusSchema
    .optional()
    .default("idle")
    .describe("shown when offline but listening to last.fm"),

  OFFLINE_ACTIVITY_STATUS: statusSchema
    .optional()
    .default("invisible")
    .describe("shown when offline and not listening to last.fm"),

  MIRROR_STATUS_FROM_DISCORD: z
    .stringbool()
    .optional()
    .default(false)
    .describe(
      "if enabled, mirrors discord status (online, offline, idle, dnd) except for when offline listening from last.fm. the following settings will be ignored if this is enabled!",
    ),

  TIMER_UPDATE_INTERVAL_SECONDS: z.coerce
    .number()
    .min(1)
    .optional()
    .default(30)
    .describe("how often timers update"),

  LASTFM_UPDATE_INTERVAL_SECONDS: z.coerce
    .number()
    .optional()
    .default(30)
    .describe("how often last.fm updates"),

  ROUND_TO_5_SECONDS: z
    .stringbool()
    .optional()
    .describe(
      "rounds timers to fancy multiple of 5 numbers - DEPRECATED",
    ) /* deprecated but still works */,

  ROUND_TO_SECONDS: z.coerce
    .number()
    .optional()
    .default(5)
    .describe("rounds timers to multiple of ... - set to 0 to disable"),

  SHOW_MULTIPLE_ACTIVITIES: z
    .stringbool()
    .optional()
    .default(true)
    .describe(
      "if enabled, shows multiple activities in the status (and follows MULTIPLE_ACTIVITIES_STYLE)",
    ),

  MULTIPLE_ACTIVITIES_STYLE: z
    .enum(["plusCount", "plusEmoji", "emoji", "text", "none"])
    .optional()
    .default("plusCount")
    .describe(multipleActivityHelpString),

  LOCAL_ACTIVITIES_FILE: z
    .string()
    .optional()
    .default("")
    .describe(
      "path to the json file written by fluxer-presence-detector - when set, locally detected games, coding apps and music are shown even without discord",
    ),

  LOCAL_CODING_TEXT: z
    .string()
    .optional()
    .default("Coding in {{name}}")
    .describe("text used for coding apps detected locally (supports {{name}})"),

  BROWSING_TEXT: z
    .string()
    .optional()
    .default("Browsing with {{name}}")
    .describe("text used when browsing in a web browser (supports {{name}}, {{browser}})"),

  BROWSING_EMOJI: fluxerEmojiSchema.optional().default("🌐"),

  BROWSING_PRIORITY: z.coerce.number().optional().default(4),

  YOUTUBE_TEXT: z
    .string()
    .optional()
    .default("Watching {{title}} on YouTube")
    .describe("text used when watching a YouTube video (supports {{title}}, {{channel}}, {{browser}})"),

  YOUTUBE_EMOJI: fluxerEmojiSchema.optional().default("📺"),

  YOUTUBE_PRIORITY: z.coerce.number().optional().default(1),

  ROBLOX_TEXT: z
    .string()
    .optional()
    .default("Roblox · {{name}} · {{players}} playing · by {{creator}} · as {{account}}")
    .describe(
      "text used for the roblox game that is currently open - it always names Roblox so the presence says which app it is (supports {{name}}, {{creator}}, {{players}}, {{account}})",
    ),

  ROBLOX_EMOJI: fluxerEmojiSchema.optional().default("🎮"),

  ROBLOX_PRIORITY: z.coerce.number().optional().default(1),

  DISCORD_TEXT: z
    .string()
    .optional()
    .default("{{app}} · {{title}}")
    .describe(
      "text used for the game that publishes a discord rich presence (supports {{app}}, {{title}}, {{details}}, {{state}})",
    ),

  DISCORD_EMOJI: fluxerEmojiSchema.optional().default("🎮"),

  DISCORD_PRIORITY: z.coerce.number().optional().default(1),

  WATCHING_EMOJI: fluxerEmojiSchema.optional().default("📺"),

  PAUSED: z
    .stringbool()
    .optional()
    .default(false)
    .describe(
      "if true, the presence is not touched at all - that is what the android version of the app needs, because both would write the same presence",
    ),

  RESTORE_STATUS_ON_EXIT: z
    .stringbool()
    .optional()
    .default(true)
    .describe(
      "if true, saves your original Fluxer status on startup and restores it when Fluxer RPC exits or Windows shuts down",
    ),

  RESTORE_ON_FLUXER_CLOSE: z
    .stringbool()
    .optional()
    .default(true)
    .describe(
      "if true, automatically restores your previous Fluxer status whenever the Fluxer app/tab is closed",
    ),

  HIDE_ROBLOX_GAME: z
    .stringbool()
    .optional()
    .default(false)
    .describe(
      "if true, hides the specific Roblox game name and icon and only shows 'Playing Roblox'",
    ),

  HIDE_STEAM_GAME: z
    .stringbool()
    .optional()
    .default(false)
    .describe(
      "if true, hides the specific Steam game name and only shows 'Playing Steam'",
    ),

  GAME_USERNAME: z
    .string()
    .optional()
    .default("")
    .describe(
      "optional gaming / Steam username appended to playing statuses (e.g. 'Playing Counter-Strike 2 · as ItsZoomi')",
    ),

  ROBLOX_USERNAME: z
    .string()
    .optional()
    .default("")
    .describe(
      "optional Roblox username override (leave blank to auto-detect from Roblox)",
    ),

  SHOW_ROBLOX_USERNAME: z
    .stringbool()
    .optional()
    .default(true)
    .describe(
      "if false, omits '· as <username>' from your Roblox status",
    ),
} as const;
