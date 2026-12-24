using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace FluxerRpcManager;

internal sealed class EnvSettings
{
    public string Token { get; set; } = string.Empty;
    public string InstanceUrl { get; set; } = "https://fluxer.com";
    public string DiscordId { get; set; } = string.Empty;
    public bool RestoreStatusOnExit { get; set; } = true;
    public bool RestoreOnFluxerClose { get; set; } = true;
    public bool HideRobloxGame { get; set; } = false;
    public bool HideSteamGame { get; set; } = false;
    public string GameUsername { get; set; } = string.Empty;
    public string RobloxUsername { get; set; } = string.Empty;
    public bool ShowRobloxUsername { get; set; } = true;
    public string OfflineActivityStatus { get; set; } = "idle";
    public string DefaultStatusText { get; set; } = "afk";
    public string DefaultStatusEmoji { get; set; } = "\U0001F42C";
    public string MultipleActivitiesStyle { get; set; } = "text";
}

internal sealed class DetectorSettings
{
    public Dictionary<string, string> ExtraCodingApps { get; set; } = new();
    public List<string> ExtraGames { get; set; } = new();
    public List<string> Ignore { get; set; } = new();
    public List<string> ExtraSteamRoots { get; set; } = new();
    public string FluxerGuildId { get; set; } = string.Empty;
    public string FluxerApiBase { get; set; } = "https://web.fluxer.app/api";
    public string EmojiBotUrl { get; set; } = string.Empty;
    public string EmojiBotSecret { get; set; } = string.Empty;
}

internal static class ConfigStore
{
    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fluxer-rpc");

    public static string StartupDir =>
        Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    public static string DesktopDir =>
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public static string StartMenuDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Fluxer Auto Presence");

    public static string EnvPath => Path.Combine(InstallDir, ".env");
    public static string DetectorConfigPath => Path.Combine(InstallDir, "detector.json");
    public static string LocalActivitiesPath => Path.Combine(InstallDir, "local-activities.json");
    public static string SavedStatusPath => Path.Combine(InstallDir, "saved-status.json");
    public static string StopSignalPath => Path.Combine(InstallDir, ".stop-rpc");
    public static string FluxerLogPath => Path.Combine(InstallDir, "fluxer.log");
    public static string DetectorLogPath => Path.Combine(InstallDir, "detector.log");

    public static string RpcExePath => Path.Combine(InstallDir, "fluxer-rpc.exe");
    public static string DetectorExePath => Path.Combine(InstallDir, "fluxer-presence-detector.exe");
    public static string ManagerExePath => Path.Combine(InstallDir, "FluxerRpcManager.exe");

    public static bool IsInstalled =>
        File.Exists(RpcExePath) && File.Exists(DetectorExePath);

    public static bool HasBundledInstallerPayloads()
    {
        var baseDir = AppContext.BaseDirectory;
        return File.Exists(Path.Combine(baseDir, "app", "fluxer-rpc.exe")) &&
               File.Exists(Path.Combine(baseDir, "app", "fluxer-presence-detector.exe"));
    }

    public static bool IsAutostartEnabled() =>
        File.Exists(Path.Combine(StartupDir, "Fluxer RPC.lnk")) &&
        File.Exists(Path.Combine(StartupDir, "Fluxer Presence Detector.lnk"));

    public static EnvSettings LoadEnv()
    {
        var s = new EnvSettings();
        if (!File.Exists(EnvPath)) return s;

        foreach (var raw in File.ReadAllLines(EnvPath, Encoding.UTF8))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim().ToUpperInvariant();
            var val = line[(eq + 1)..].Trim().Trim('"');

            switch (key)
            {
                case "TOKEN": s.Token = val; break;
                case "INSTANCE_URL": if (!string.IsNullOrWhiteSpace(val)) s.InstanceUrl = val; break;
                case "DISCORD_ID": s.DiscordId = val; break;
                case "RESTORE_STATUS_ON_EXIT": s.RestoreStatusOnExit = !val.Equals("false", StringComparison.OrdinalIgnoreCase); break;
                case "RESTORE_ON_FLUXER_CLOSE": s.RestoreOnFluxerClose = !val.Equals("false", StringComparison.OrdinalIgnoreCase); break;
                case "HIDE_ROBLOX_GAME": s.HideRobloxGame = val.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                case "HIDE_STEAM_GAME": s.HideSteamGame = val.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                case "GAME_USERNAME": s.GameUsername = val; break;
                case "ROBLOX_USERNAME": s.RobloxUsername = val; break;
                case "SHOW_ROBLOX_USERNAME": s.ShowRobloxUsername = !val.Equals("false", StringComparison.OrdinalIgnoreCase); break;
                case "OFFLINE_ACTIVITY_STATUS": if (!string.IsNullOrWhiteSpace(val)) s.OfflineActivityStatus = val; break;
                case "DEFAULT_STATUS_TEXT": s.DefaultStatusText = val; break;
                case "DEFAULT_STATUS_EMOJI": if (!string.IsNullOrWhiteSpace(val)) s.DefaultStatusEmoji = val; break;
                case "MULTIPLE_ACTIVITIES_STYLE": if (!string.IsNullOrWhiteSpace(val)) s.MultipleActivitiesStyle = val; break;
            }
        }

        return s;
    }

    public static void SaveEnv(EnvSettings s)
    {
        Directory.CreateDirectory(InstallDir);

        var eGame = "\U0001F3AE";
        var eGlobe = "\U0001F310";
        var eTv = "\U0001F4FA";
        var defaultEmoji = string.IsNullOrWhiteSpace(s.DefaultStatusEmoji) ? "\U0001F42C" : s.DefaultStatusEmoji.Trim();

        var content =
$$$"""
# ---- Fluxer Auto Presence configuration (by ItsZoomi) ----
# Managed by FluxerRpcManager. Edit via the GUI or directly here.

TOKEN={{{s.Token.Trim()}}}
INSTANCE_URL={{{(string.IsNullOrWhiteSpace(s.InstanceUrl) ? "https://fluxer.com" : s.InstanceUrl.Trim())}}}
DISCORD_ID={{{s.DiscordId.Trim()}}}

# ---- local detection ----
LOCAL_ACTIVITIES_FILE=
LOCAL_CODING_TEXT=Coding in {{name}}

# ---- status restore ----
RESTORE_STATUS_ON_EXIT={{{(s.RestoreStatusOnExit ? "true" : "false")}}}
RESTORE_ON_FLUXER_CLOSE={{{(s.RestoreOnFluxerClose ? "true" : "false")}}}

# ---- privacy & game usernames ----
HIDE_ROBLOX_GAME={{{(s.HideRobloxGame ? "true" : "false")}}}
HIDE_STEAM_GAME={{{(s.HideSteamGame ? "true" : "false")}}}
GAME_USERNAME={{{s.GameUsername.Trim()}}}
ROBLOX_USERNAME={{{s.RobloxUsername.Trim()}}}
SHOW_ROBLOX_USERNAME={{{(s.ShowRobloxUsername ? "true" : "false")}}}

# ---- timing ----
TIMER_UPDATE_INTERVAL_SECONDS=1
ROUND_TO_SECONDS=1
SHOW_ACTIVITY_TIME=true
SHOW_MUSIC_TIME=true

# ---- display ----
SHOW_MULTIPLE_ACTIVITIES=true
MULTIPLE_ACTIVITIES_STYLE={{{s.MultipleActivitiesStyle}}}

ROBLOX_PRIORITY=0
DISCORD_PRIORITY=0
MUSIC_PRIORITY=1
YOUTUBE_PRIORITY=1
PLAYING_PRIORITY=2
CODING_PRIORITY=3
BROWSING_PRIORITY=4

MUSIC_TEXT={{artist}} - {{song}}
PLAYING_TEXT={{action}} {{name}}

ROBLOX_TEXT=Roblox · {{name}} · {{players}} playing · by {{creator}} · as {{account}}
ROBLOX_EMOJI={{{eGame}}}

DISCORD_TEXT={{app}} · {{title}}
DISCORD_EMOJI={{{eGame}}}

BROWSING_TEXT=Browsing with {{name}}
BROWSING_EMOJI={{{eGlobe}}}
YOUTUBE_TEXT=Watching {{title}} on YouTube
YOUTUBE_EMOJI={{{eTv}}}

# ---- statuses ----
OFFLINE_ACTIVITY_STATUS={{{s.OfflineActivityStatus}}}
ONLINE_STATUS={{{s.OfflineActivityStatus}}}
ACTIVITY_STATUS=online
MUSIC_STATUS=online

ENABLE_DEFAULT_STATUS=true
DEFAULT_STATUS_TEXT={{{s.DefaultStatusText}}}
DEFAULT_STATUS_EMOJI={{{defaultEmoji}}}
""";

        File.WriteAllText(EnvPath, content, new UTF8Encoding(false));
    }

    public static DetectorSettings LoadDetectorConfig()
    {
        if (!File.Exists(DetectorConfigPath)) return new DetectorSettings();
        try
        {
            var json = File.ReadAllText(DetectorConfigPath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<DetectorSettings>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            return parsed ?? new DetectorSettings();
        }
        catch
        {
            return new DetectorSettings();
        }
    }

    public static void SaveDetectorConfig(DetectorSettings cfg)
    {
        Directory.CreateDirectory(InstallDir);
        var payload = new Dictionary<string, object?>
        {
            ["//"] = "Fluxer Auto Presence detector overrides (by ItsZoomi)",
            ["extraCodingApps"] = cfg.ExtraCodingApps,
            ["extraGames"] = cfg.ExtraGames,
            ["ignore"] = cfg.Ignore,
            ["extraSteamRoots"] = cfg.ExtraSteamRoots,
            ["fluxerGuildId"] = cfg.FluxerGuildId.Trim(),
            ["fluxerApiBase"] = string.IsNullOrWhiteSpace(cfg.FluxerApiBase) ? "https://web.fluxer.app/api" : cfg.FluxerApiBase.Trim(),
            ["emojiBotUrl"] = cfg.EmojiBotUrl.Trim(),
            ["emojiBotSecret"] = cfg.EmojiBotSecret.Trim(),
        };
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(DetectorConfigPath, json, new UTF8Encoding(false));
    }

    public static bool IsProcessRunning(string name) =>
        Process.GetProcessesByName(name).Length > 0;

    public static async Task StopAllGracefullyAsync()
    {
        try
        {
            if (IsProcessRunning("fluxer-rpc"))
            {
                Directory.CreateDirectory(InstallDir);
                File.WriteAllText(StopSignalPath, "stop");
                for (var i = 0; i < 20; i++)
                {
                    if (!IsProcessRunning("fluxer-rpc")) break;
                    await Task.Delay(200);
                }
            }
        }
        catch { }

        foreach (var procName in new[] { "fluxer-rpc", "fluxer-presence-detector", "tray_windows_release" })
        {
            foreach (var p in Process.GetProcessesByName(procName))
            {
                try { p.Kill(); } catch { }
            }
        }

        try { if (File.Exists(StopSignalPath)) File.Delete(StopSignalPath); } catch { }
        await Task.Delay(350);
    }

    public static async Task StartAllAsync()
    {
        if (!IsInstalled) return;
        if (!IsProcessRunning("fluxer-presence-detector"))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = DetectorExePath,
                WorkingDirectory = InstallDir,
                WindowStyle = ProcessWindowStyle.Hidden,
                UseShellExecute = true,
            });
            await Task.Delay(600);
        }

        if (!IsProcessRunning("fluxer-rpc"))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = RpcExePath,
                WorkingDirectory = InstallDir,
                UseShellExecute = true,
            });
            await Task.Delay(800);
        }
    }

    public static async Task InstallFromBundleAsync(bool enableAutostart, bool createDesktopShortcut)
    {
        await StopAllGracefullyAsync();
        Directory.CreateDirectory(InstallDir);

        var baseDir = AppContext.BaseDirectory;
        var srcRpc = Path.Combine(baseDir, "app", "fluxer-rpc.exe");
        var srcDet = Path.Combine(baseDir, "app", "fluxer-presence-detector.exe");

        if (File.Exists(srcRpc))
            File.Copy(srcRpc, RpcExePath, overwrite: true);
        if (File.Exists(srcDet))
            File.Copy(srcDet, DetectorExePath, overwrite: true);

        var selfExe = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(selfExe) &&
            !string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(ManagerExePath), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(selfExe, ManagerExePath, overwrite: true);
        }

        SetAutostart(enableAutostart);

        Directory.CreateDirectory(StartMenuDir);
        CreateShortcut(Path.Combine(StartMenuDir, "Fluxer RPC Manager.lnk"), ManagerExePath, InstallDir, "Fluxer Auto Presence Manager by ItsZoomi");

        if (createDesktopShortcut)
        {
            CreateShortcut(Path.Combine(DesktopDir, "Fluxer RPC Manager.lnk"), ManagerExePath, InstallDir, "Fluxer Auto Presence Manager by ItsZoomi");
        }
    }

    public static void SetAutostart(bool enabled)
    {
        var s1 = Path.Combine(StartupDir, "Fluxer Presence Detector.lnk");
        var s2 = Path.Combine(StartupDir, "Fluxer RPC.lnk");

        if (enabled)
        {
            CreateShortcut(s1, DetectorExePath, InstallDir, "Fluxer Presence Detector (by ItsZoomi)");
            CreateShortcut(s2, RpcExePath, InstallDir, "Fluxer Auto Presence (by ItsZoomi)");
        }
        else
        {
            try { if (File.Exists(s1)) File.Delete(s1); } catch { }
            try { if (File.Exists(s2)) File.Delete(s2); } catch { }
        }
    }

    public static async Task UninstallAsync(bool deleteConfig)
    {
        await StopAllGracefullyAsync();
        SetAutostart(false);

        try { File.Delete(Path.Combine(DesktopDir, "Fluxer RPC Manager.lnk")); } catch { }
        try { if (Directory.Exists(StartMenuDir)) Directory.Delete(StartMenuDir, true); } catch { }

        if (deleteConfig)
        {
            foreach (var f in Directory.GetFiles(InstallDir))
            {
                if (string.Equals(Path.GetFullPath(f), Path.GetFullPath(Environment.ProcessPath ?? ""), StringComparison.OrdinalIgnoreCase))
                    continue;
                try { File.Delete(f); } catch { }
            }
        }
        else
        {
            try { File.Delete(RpcExePath); } catch { }
            try { File.Delete(DetectorExePath); } catch { }
        }
    }

    public static void CreateShortcut(string shortcutPath, string targetPath, string workDir, string description)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic? shell = Activator.CreateInstance(shellType);
        if (shell is null) return;
        dynamic shortcut = shell.CreateShortcut(shortcutPath);
        shortcut.TargetPath = targetPath;
        shortcut.WorkingDirectory = workDir;
        shortcut.Description = description;
        shortcut.Save();
    }
}
