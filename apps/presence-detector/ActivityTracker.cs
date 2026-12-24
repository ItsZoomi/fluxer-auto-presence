using System.Text.RegularExpressions;

namespace FluxerPresenceDetector;

/// <summary>
/// Turns the raw Windows state (processes, windows, Steam manifests, media sessions) into the
/// activity list that gets published for fluxer-rpc.
/// </summary>
internal sealed class ActivityTracker
{
    private readonly SteamLibrary _steam;
    private readonly MediaSessionDetector _media = new();
    private readonly RobloxTracker _roblox;
    private readonly DiscordRpcBridge _discord = new();
    private readonly FluxerEmojiUploader? _discordUploader;
    private readonly DetectorConfig _config;
    private readonly CpuSampler _cpu = new();
    private readonly Dictionary<string, DateTimeOffset> _seenSince = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _lastSeen = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _appIconDirectory;
    private string? _lastYouTubeTitle;
    private string? _lastYouTubeBrowser;

    /// <summary>How long an activity is remembered after it disappeared (seconds).</summary>
    private const int GraceSeconds = 20;

    private static readonly Regex WindowTitleNoise = new(@"\s+-\s+(Steam|SteamVR|Discord|Microsoft Edge|Chrome)$", RegexOptions.IgnoreCase);

    private static readonly Regex BrowserTitleSuffix = new(
        @"\s+[-—–]\s+(?:(?:Work|Personal|Profile\s+\d+|Guest)\s+[-—–]\s+)?(?:Zen Browser|Google Chrome|Chrome|Microsoft\s*Edge|Edge|Mozilla Firefox|Firefox(?:\s+Developer Edition|\s+Nightly)?|Brave|Opera(?:\s+GX)?|Vivaldi|Arc|Waterfox|LibreWolf|Floorp|Thorium|Chromium|Yandex Browser|DuckDuckGo|Mullvad Browser|Pale Moon|Basilisk|Midori|Supermium|Comet|Dia|Helium)(?:\s*\([^)]*\))?$",
        RegexOptions.IgnoreCase);

    private static readonly Regex EdgeExtraPages = new(@"\s+and\s+\d+\s+more\s+pages?$", RegexOptions.IgnoreCase);
    private static readonly Regex YouTubeSuffix = new(@"\s+[-—–]\s+YouTube$", RegexOptions.IgnoreCase);
    private static readonly Regex LeadingBadge = new(@"^\(\d+\+?\)\s*");

    private sealed record BrowserWindowEntry(string BrowserName, Native.WindowInfo Window, bool IsForeground, string? YouTubeTitle);

    public ActivityTracker(DetectorConfig config)
    {
        _config = config;
        _steam = new SteamLibrary(config.ExtraSteamRoots);

        _appIconDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "fluxer-rpc",
            "app-icons");

        FluxerEmojiUploader? uploader = null;
        var hasBot = !string.IsNullOrWhiteSpace(config.EmojiBotUrl);
        var hasGuild = !string.IsNullOrWhiteSpace(config.FluxerGuildId);
        if (hasBot || hasGuild)
        {
            var token = ReadFluxerToken() ?? string.Empty;
            if (hasBot || !string.IsNullOrWhiteSpace(token))
            {
                var stateDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "fluxer-rpc");

                uploader = new FluxerEmojiUploader(
                    config.FluxerGuildId,
                    token,
                    config.FluxerApiBase,
                    Path.Combine(stateDirectory, "roblox-emoji-map.json"),
                    config.EmojiBotUrl,
                    config.EmojiBotSecret);

                _discordUploader = new FluxerEmojiUploader(
                    config.FluxerGuildId,
                    token,
                    config.FluxerApiBase,
                    Path.Combine(stateDirectory, "discord-emoji-map.json"),
                    config.EmojiBotUrl,
                    config.EmojiBotSecret);
            }
        }

        _roblox = new RobloxTracker(uploader);
    }

    /// <summary>Reads the fluxer token from the fluxer-rpc configuration file.</summary>
    private static string? ReadFluxerToken()
    {
        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "fluxer-rpc",
                ".env");

            if (!File.Exists(path))
                return null;

            foreach (var line in File.ReadAllLines(path))
            {
                if (!line.StartsWith("TOKEN=", StringComparison.OrdinalIgnoreCase))
                    continue;

                return line["TOKEN=".Length..].Trim().Trim('"');
            }
        }
        catch
        {
            // ignored
        }

        return null;
    }

    public async Task<LocalPresence> DetectAsync(bool dump = false)
    {
        _steam.RefreshIfStale();

        if (dump)
        {
            Console.WriteLine($"  steam libraries: {_steam.LibraryCount}, games: {_steam.GameCount}");
            foreach (var (dir, name) in _steam.Games)
                Console.WriteLine($"  steam game   {name}  ({dir})");
        }

        var processes = Native.EnumerateProcesses();
        var windows = Native.EnumerateTopLevelWindows();
        var foregroundPid = Native.ProcessIdOfForegroundWindow();

        _cpu.Sample(processes);

        var coding = new Dictionary<string, LocalActivity>(StringComparer.OrdinalIgnoreCase);
        var games = new Dictionary<string, LocalActivity>(StringComparer.OrdinalIgnoreCase);
        var livePids = new HashSet<uint>();

        var foregroundHandle = Native.GetForegroundWindow();

        // All visible top-level windows per PID (unfiltered by DeniedWindowTitleFragments)
        // so browser tabs whose titles happen to contain words like "Search", "Settings" or "Steam"
        // are still recognized as browser windows.
        var allWindowsByPid = new Dictionary<uint, List<Native.WindowInfo>>();
        // Best window per process for generic game detection: largest visible non-denied window.
        var windowByPid = new Dictionary<uint, Native.WindowInfo>();
        foreach (var window in windows)
        {
            if (window.Width < 200 || window.Height < 120)
                continue;

            if (!allWindowsByPid.TryGetValue(window.ProcessId, out var pidWindows))
            {
                pidWindows = new List<Native.WindowInfo>();
                allWindowsByPid[window.ProcessId] = pidWindows;
            }
            pidWindows.Add(window);

            if (IsDeniedWindow(window))
                continue;

            if (!windowByPid.TryGetValue(window.ProcessId, out var current) ||
                window.Width * window.Height > current.Width * current.Height)
            {
                windowByPid[window.ProcessId] = window;
            }
        }

        var browserWindows = new List<BrowserWindowEntry>();

        foreach (var process in processes)
        {
            if (_config.Ignore.Any(i => i.Equals(process.Name, StringComparison.OrdinalIgnoreCase)))
                continue;

            var path = process.Path;
            var cpu = _cpu.PercentOf((int)process.Id);

            // ---- coding tools -------------------------------------------------
            if (AppCatalog.CodingApps.TryGetValue(process.Name, out var codingName) ||
                _config.ExtraCodingApps.TryGetValue(process.Name, out codingName))
            {
                if (!coding.ContainsKey(codingName))
                {
                    coding[codingName] = new LocalActivity
                    {
                        Kind = "coding",
                        Name = codingName,
                        StartedAt = MarkSeen("coding:" + codingName),
                    };
                }

                if (dump) Console.WriteLine($"  coding   {process.Name} -> {codingName} (cpu {cpu:F1}%)");
                continue;
            }

            // ---- browsers ------------------------------------------------------
            if (TryResolveBrowserName(process, out var browserName))
            {
                if (allWindowsByPid.TryGetValue(process.Id, out var bWindows))
                {
                    foreach (var bw in bWindows)
                    {
                        var ytTitle = TryExtractYouTubeTitle(bw.Title, out var extracted) ? extracted : null;
                        var isFg = bw.Handle == foregroundHandle || process.Id == foregroundPid;
                        browserWindows.Add(new BrowserWindowEntry(browserName, bw, isFg, ytTitle));
                        if (dump)
                            Console.WriteLine($"  browser  {process.Name} -> {browserName} (fg={isFg}, yt='{ytTitle ?? ""}')");
                    }
                }
                continue;
            }

            if (AppCatalog.NeverGames.Contains(process.Name))
                continue;

            // ---- games ---------------------------------------------------------
            var steamGame = _steam.ResolveGame(path);
            if (steamGame is not null)
            {
                AddGame(games, "name:" + steamGame, steamGame, process.Id, "Steam");
                livePids.Add(process.Id);
                if (dump) Console.WriteLine($"  steam    {process.Name} -> {steamGame}");
                continue;
            }

            if (AppCatalog.KnownGames.TryGetValue(process.Name, out var knownGame) ||
                _config.ExtraGames.Any(g => g.Equals(process.Name, StringComparison.OrdinalIgnoreCase)))
            {
                AddGame(games, "name:" + knownGame, knownGame ?? CleanTitle(process.Name), process.Id);
                livePids.Add(process.Id);
                if (dump) Console.WriteLine($"  known    {process.Name} -> {knownGame}");
                continue;
            }

            // Generic fallback for games that are not known and not on Steam:
            // the app needs a real window and it has to be actively burning CPU.
            if (!windowByPid.TryGetValue(process.Id, out var window))
                continue;

            if (!IsPlausibleGame(process, window, cpu, out var reason))
            {
                if (dump)
                {
                    var detail = _cpu.DetailOf((int)process.Id);
                    Console.WriteLine($"  skip     {process.Name} ({reason}; cpuMs={detail.CpuMs} d={detail.DeltaMs} wall={detail.WallMs})");
                }

                continue;
            }

            var title = CleanTitle(window.Title);
            if (string.IsNullOrWhiteSpace(title))
                continue;

            // Keyed by process so a window title that keeps changing (game notifications,
            // download progress, ...) does not restart the activity timer.
            AddGame(games, "pid:" + process.Id, title, process.Id);
            livePids.Add(process.Id);
            if (dump)
                Console.WriteLine($"  generic  {process.Name} ({path}) -> {title} (cpu {cpu:F1}%, {window.Width}x{window.Height})");
        }

        var activities = new List<LocalActivity>();

        foreach (var activity in coding.Values)
            activities.Add(activity);

        foreach (var activity in games.Values)
            activities.Add(activity);

        var media = await _media.GetCurrentAsync();
        if (dump)
        {
            foreach (var session in await _media.ListSessionsAsync())
                Console.WriteLine($"  session  {session}");
        }

        // ---- browser & YouTube --------------------------------------------
        var mediaConsumedByYouTube = false;
        var ytWindow = PickBestYouTubeWindow(browserWindows, media);

        if (ytWindow is not null && ytWindow.YouTubeTitle is not null)
        {
            _lastYouTubeTitle = ytWindow.YouTubeTitle;
            _lastYouTubeBrowser = ytWindow.BrowserName;

            var mediaMatchesYt = media is not null && TitlesMatch(media.Title, ytWindow.YouTubeTitle);
            if (mediaMatchesYt)
                mediaConsumedByYouTube = true;

            activities.Add(new LocalActivity
            {
                Kind = "youtube",
                Name = ytWindow.BrowserName,
                Title = ytWindow.YouTubeTitle,
                Artist = mediaMatchesYt ? media!.Artist : null,
                SourceApp = ytWindow.BrowserName,
                StartedAt = (mediaMatchesYt ? media!.StartedAt : null) ?? MarkSeen("youtube:" + ytWindow.YouTubeTitle),
                DurationSeconds = mediaMatchesYt ? media!.DurationSeconds : null,
            });

            if (dump) Console.WriteLine($"  youtube  {ytWindow.YouTubeTitle} ({ytWindow.BrowserName})");
        }
        else if (browserWindows.Count > 0 &&
                 media is not null &&
                 !string.IsNullOrWhiteSpace(_lastYouTubeTitle) &&
                 TitlesMatch(media.Title, _lastYouTubeTitle))
        {
            // YouTube video is still playing in a background tab of an open browser.
            mediaConsumedByYouTube = true;
            var ytBrowser = _lastYouTubeBrowser ?? PickBestBrowserWindow(browserWindows).BrowserName;

            activities.Add(new LocalActivity
            {
                Kind = "youtube",
                Name = ytBrowser,
                Title = media.Title,
                Artist = media.Artist,
                SourceApp = ytBrowser,
                StartedAt = media.StartedAt ?? MarkSeen("youtube:" + media.Title),
                DurationSeconds = media.DurationSeconds,
            });

            if (dump) Console.WriteLine($"  youtube  {media.Title} ({ytBrowser}, background tab)");
        }
        else if (browserWindows.Count > 0)
        {
            var activeBrowser = PickBestBrowserWindow(browserWindows);
            activities.Add(new LocalActivity
            {
                Kind = "browsing",
                Name = activeBrowser.BrowserName,
                StartedAt = MarkSeen("browsing:" + activeBrowser.BrowserName),
            });

            if (dump) Console.WriteLine($"  browsing {activeBrowser.BrowserName}");
        }
        else
        {
            _lastYouTubeTitle = null;
            _lastYouTubeBrowser = null;
        }

        if (!mediaConsumedByYouTube && media is not null && !string.IsNullOrWhiteSpace(media.Title))
        {
            activities.Add(new LocalActivity
            {
                Kind = "music",
                Title = media.Title,
                Artist = media.Artist,
                Album = media.Album,
                SourceApp = media.SourceApp,
                StartedAt = media.StartedAt ?? MarkSeen("music"),
                DurationSeconds = media.DurationSeconds,
            });

            if (dump) Console.WriteLine($"  music    {media.Artist} - {media.Title} ({media.SourceApp})");
        }

        var roblox = await _roblox.GetCurrentAsync(processes);
        if (dump) Console.WriteLine("  " + await _roblox.DescribeAsync());

        if (roblox is not null)
        {
            activities.Add(new LocalActivity
            {
                Kind = "roblox",
                Name = roblox.Name,
                Creator = roblox.Creator,
                Players = roblox.Players,
                Account = roblox.Account,
                UniverseId = roblox.UniverseId,
                PlaceId = roblox.PlaceId,
                ImageUrl = roblox.ImageUrl,
                EmojiId = roblox.EmojiId,
                StartedAt = roblox.StartedAt,
            });

            if (dump)
                Console.WriteLine($"  roblox   {roblox.Name} by {roblox.Creator} ({roblox.Players} playing) as {roblox.Account}");
        }

        var discord = _discord.Current;
        if (discord is not null)
        {
            var appName = ResolveDiscordAppName(discord.Pid, windowByPid, processes);
            var assetKey = discord.LargeImage ?? discord.SmallImage;

            // Discord serves the rich presence images from the app assets cdn. The key and the
            // application id are both known, so the url can be built without asking discord.
            var iconUrl = !string.IsNullOrWhiteSpace(discord.AppId) && !string.IsNullOrWhiteSpace(assetKey)
                ? $"https://cdn.discordapp.com/app-assets/{discord.AppId}/{assetKey}.png"
                : null;

            string? emojiId = null;
            if (_discordUploader is { Enabled: true } && !string.IsNullOrWhiteSpace(discord.AppId))
            {
                // The icon of the program that published the presence. The discord cdn cannot
                // give out the icon of every app, so a local icon is used first - that way
                // every app shows its own picture instead of a shared fallback.
                var localIcon = Path.Combine(_appIconDirectory, discord.AppId + ".png");
                if (File.Exists(localIcon))
                {
                    emojiId = await _discordUploader.GetEmojiFromFileAsync(
                        $"{discord.AppId}_local", localIcon, appName);
                }

                if (emojiId is null && iconUrl is not null)
                {
                    emojiId = await _discordUploader.GetEmojiAsync(
                        $"{discord.AppId}_{assetKey}", iconUrl, appName);
                }
            }

            activities.Add(new LocalActivity
            {
                Kind = "discord",
                Name = appName,
                Title = discord.BestLine,
                Details = discord.Details,
                State = discord.State,
                AppId = discord.AppId,
                ImageUrl = iconUrl,
                EmojiId = emojiId,
                StartedAt = discord.StartedAt ?? MarkSeen("discord:" + appName),
            });

            // The generic window title detection reports the same app, and the rich presence
            // is the better version of it, so the plain one is dropped.
            activities.RemoveAll(a => a.Kind == "playing" &&
                string.Equals(a.Name, appName, StringComparison.OrdinalIgnoreCase));

            if (dump) Console.WriteLine($"  discord  {appName} -> {discord.BestLine}");
        }

        var fluxerOpen =
            processes.Any(p => p.Name.Equals("Fluxer.exe", StringComparison.OrdinalIgnoreCase)) ||
            browserWindows.Any(b => b.Window.Title.Contains("Fluxer", StringComparison.OrdinalIgnoreCase));

        PruneSeen(activities, livePids);
        return new LocalPresence
        {
            UpdatedAt = DateTimeOffset.UtcNow,
            FluxerOpen = fluxerOpen,
            Activities = activities,
        };
    }

    /// <summary>
    /// Works out which app published a discord rich presence. The client sends its process id,
    /// so the window title of that process is the name of the app.
    /// </summary>
    private static string ResolveDiscordAppName(
        int pid,
        Dictionary<uint, Native.WindowInfo> windowByPid,
        List<Native.ProcessInfo> processes)
    {
        if (pid > 0 && windowByPid.TryGetValue((uint)pid, out var window))
        {
            var title = CleanTitle(window.Title);
            if (!string.IsNullOrWhiteSpace(title))
                return title;
        }

        if (pid > 0)
        {
            var process = processes.FirstOrDefault(p => p.Id == (uint)pid);
            if (process is not null && !string.IsNullOrWhiteSpace(process.Name))
                return Path.GetFileNameWithoutExtension(process.Name);
        }

        return "Discord";
    }

    private void AddGame(Dictionary<string, LocalActivity> games, string key, string displayName, uint pid, string? sourceApp = null)
    {
        if (games.TryGetValue(key, out var existing))
        {
            // Keep the original start time, but follow a changing window title.
            if (existing.Name != displayName || (sourceApp is not null && existing.SourceApp is null))
                games[key] = existing with { Name = displayName, SourceApp = sourceApp ?? existing.SourceApp };

            return;
        }

        games[key] = new LocalActivity
        {
            Kind = "playing",
            Name = displayName,
            SourceApp = sourceApp,
            StartedAt = MarkSeen("pid:" + pid),
        };
    }

    private bool IsDeniedWindow(Native.WindowInfo window)
    {
        foreach (var fragment in AppCatalog.DeniedWindowTitleFragments)
        {
            if (window.Title.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private bool IsPlausibleGame(Native.ProcessInfo process, Native.WindowInfo window, double cpuPercent, out string reason)
    {
        reason = string.Empty;
        var path = process.Path;
        if (string.IsNullOrWhiteSpace(path))
        {
            reason = "no path";
            return false;
        }

        // Never treat Windows system binaries or store apps as games.
        if (path.Contains(@"\Windows\", StringComparison.OrdinalIgnoreCase) ||
            path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) ||
            path.Contains(@"\Program Files\Common Files\", StringComparison.OrdinalIgnoreCase))
        {
            reason = "system path";
            return false;
        }

        // The window has to look like a game window, not a small utility dialog.
        if (window.Width < 600 || window.Height < 400)
        {
            reason = $"small window {window.Width}x{window.Height}";
            return false;
        }

        // A game keeps the CPU busy. An idle editor does not.
        if (cpuPercent < 3.0)
        {
            reason = $"low cpu {cpuPercent:F1}%";
            return false;
        }

        var title = window.Title.Trim();

        // Window titles that look like a file path or a shell object are not games.
        if (title.Contains(@"\") || title.Contains("://"))
        {
            reason = "path like title";
            return false;
        }

        if (title.Length < 2)
        {
            reason = "empty title";
            return false;
        }

        // "index.html - Chrome" style titles.
        title = WindowTitleNoise.Replace(title, string.Empty);
        if (title.Length < 2)
        {
            reason = "noise title";
            return false;
        }

        return true;
    }

    private bool TryResolveBrowserName(Native.ProcessInfo process, out string browserName)
    {
        if (!_config.ExtraBrowsers.TryGetValue(process.Name, out browserName!) &&
            !AppCatalog.Browsers.TryGetValue(process.Name, out browserName!))
        {
            browserName = string.Empty;
            return false;
        }

        if (!string.IsNullOrWhiteSpace(process.Path))
        {
            if (process.Name.Equals("opera.exe", StringComparison.OrdinalIgnoreCase) &&
                process.Path.Contains("Opera GX", StringComparison.OrdinalIgnoreCase))
            {
                browserName = "Opera GX";
            }
            else if (process.Name.Equals("firefox.exe", StringComparison.OrdinalIgnoreCase))
            {
                if (process.Path.Contains("Tor Browser", StringComparison.OrdinalIgnoreCase))
                    browserName = "Tor Browser";
                else if (process.Path.Contains("Developer Edition", StringComparison.OrdinalIgnoreCase))
                    browserName = "Firefox Developer Edition";
            }
        }

        return true;
    }

    private static bool TryExtractYouTubeTitle(string windowTitle, out string videoTitle)
    {
        videoTitle = string.Empty;
        if (string.IsNullOrWhiteSpace(windowTitle))
            return false;

        // Strip zero-width characters (e.g. Microsoft\u200B Edge)
        var cleaned = windowTitle.Replace("\u200B", string.Empty).Replace("\uFEFF", string.Empty).Trim();
        cleaned = BrowserTitleSuffix.Replace(cleaned, string.Empty).Trim();
        cleaned = EdgeExtraPages.Replace(cleaned, string.Empty).Trim();

        if (!YouTubeSuffix.IsMatch(cleaned))
            return false;

        var title = YouTubeSuffix.Replace(cleaned, string.Empty).Trim();
        title = LeadingBadge.Replace(title, string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(title) ||
            title.Equals("YouTube", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        videoTitle = title;
        return true;
    }

    private static BrowserWindowEntry? PickBestYouTubeWindow(List<BrowserWindowEntry> browserWindows, MediaInfo? media)
    {
        var ytWindows = browserWindows.Where(w => !string.IsNullOrWhiteSpace(w.YouTubeTitle)).ToList();
        if (ytWindows.Count == 0)
            return null;

        // Prefer a YouTube window whose video is actively playing in GSMTC.
        if (media is not null && !string.IsNullOrWhiteSpace(media.Title))
        {
            var playingMatch = ytWindows.FirstOrDefault(w => TitlesMatch(media.Title, w.YouTubeTitle!));
            if (playingMatch is not null)
                return playingMatch;
        }

        // Otherwise prefer the foreground YouTube window, then the largest one.
        return ytWindows
            .OrderByDescending(w => w.IsForeground)
            .ThenByDescending(w => (long)w.Window.Width * w.Window.Height)
            .First();
    }

    private static BrowserWindowEntry PickBestBrowserWindow(List<BrowserWindowEntry> browserWindows)
    {
        return browserWindows
            .OrderByDescending(w => w.IsForeground)
            .ThenByDescending(w => (long)w.Window.Width * w.Window.Height)
            .First();
    }

    private static bool TitlesMatch(string a, string b)
    {
        var na = LeadingBadge.Replace(a.Trim(), string.Empty).Trim();
        var nb = LeadingBadge.Replace(b.Trim(), string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(na) || string.IsNullOrWhiteSpace(nb))
            return false;

        return na.Equals(nb, StringComparison.OrdinalIgnoreCase) ||
               na.Contains(nb, StringComparison.OrdinalIgnoreCase) ||
               nb.Contains(na, StringComparison.OrdinalIgnoreCase);
    }

    private static string CleanTitle(string value)
    {
        return WindowTitleNoise.Replace(value.Trim(), string.Empty).Trim();
    }

    private DateTimeOffset MarkSeen(string key)
    {
        var now = DateTimeOffset.UtcNow;
        _lastSeen[key] = now;

        if (!_seenSince.TryGetValue(key, out var since))
        {
            since = now;
            _seenSince[key] = since;
        }

        return since;
    }

    private void PruneSeen(List<LocalActivity> activities, HashSet<uint> livePids)
    {
        var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var activity in activities)
        {
            switch (activity.Kind)
            {
                case "coding":
                    live.Add("coding:" + activity.Name);
                    break;
                case "browsing":
                    live.Add("browsing:" + activity.Name);
                    break;
                case "youtube":
                    live.Add("youtube:" + activity.Title);
                    break;
                case "music":
                    live.Add("music");
                    break;
            }
        }

        foreach (var pid in livePids)
            live.Add("pid:" + pid);

        // Activities that vanished are kept for a grace period so a short detection gap
        // does not restart the elapsed timer.
        var cutoff = DateTimeOffset.UtcNow.AddSeconds(-GraceSeconds);
        foreach (var key in _seenSince.Keys.ToList())
        {
            if (live.Contains(key))
                continue;

            if (_lastSeen.TryGetValue(key, out var lastSeen) && lastSeen > cutoff)
                continue;

            _seenSince.Remove(key);
            _lastSeen.Remove(key);
        }
    }
}
