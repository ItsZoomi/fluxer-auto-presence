using System.Text.Json;
using System.Text.RegularExpressions;

namespace FluxerPresenceDetector;

/// <summary>
/// Figures out which Roblox game the user is currently playing.
///
/// The Roblox client logs every game join into
/// %LOCALAPPDATA%\Roblox\logs\*_Player_*_last.log with the place and universe id, and the
/// game metadata (name, creator, live player count, icon) comes from the public Roblox API.
/// </summary>
internal sealed class RobloxTracker
{
    private static readonly Regex GameJoinPattern = new(
        @"^(?<ts>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d+)Z.*GameJoinLoadTime.*placeid:(?<place>\d+).*universeid:(?<universe>\d+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex DisconnectPattern = new(
        @"^(?<ts>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d+)Z.*Client:Disconnect",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(8),
    };

    private static readonly string UserAgent =
        "FluxerPresenceDetector/1.0 (Windows; presence tracker)";

    private readonly Dictionary<long, RobloxGameInfo> _gameCache = new();
    private readonly Dictionary<long, (string Url, DateTimeOffset At)> _thumbnailCache = new();
    private readonly FluxerEmojiUploader? _uploader;

    private DateTimeOffset _lastGameRefresh = DateTimeOffset.MinValue;
    private string? _accountName;
    private DateTimeOffset _accountReadAt = DateTimeOffset.MinValue;

    public bool IsClientRunning(IEnumerable<Native.ProcessInfo> processes) =>
        processes.Any(p => p.Name.Equals("RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase));

    public RobloxTracker(FluxerEmojiUploader? uploader)
    {
        _uploader = uploader;
    }

    /// <summary>Returns the current Roblox activity, or null when the user is not in a game.</summary>
    public async Task<RobloxActivity?> GetCurrentAsync(IEnumerable<Native.ProcessInfo> processes)
    {
        if (!IsClientRunning(processes))
            return null;

        var join = FindCurrentGameJoin();
        if (join is null)
            return null;

        var (universeId, placeId, joinedAt) = join.Value;

        var game = await GetGameInfoAsync(universeId);
        if (game is null)
            return null;

        string? emojiId = null;
        if (_uploader is { Enabled: true })
        {
            emojiId = await _uploader.GetEmojiAsync(universeId.ToString(), game.ImageUrl, game.Name);
        }

        return new RobloxActivity
        {
            Kind = "roblox",
            Name = game.Name,
            Creator = game.Creator,
            Players = game.Playing,
            Account = GetAccountName(),
            UniverseId = universeId,
            PlaceId = placeId,
            ImageUrl = game.ImageUrl,
            EmojiId = emojiId,
            StartedAt = joinedAt,
        };
    }

    /// <summary>Diagnostics about the roblox log, used by the dump mode.</summary>
    public async Task<string> DescribeAsync()
    {
        var parse = ParseLog();

        if (parse.LastJoin is null)
            return "roblox log: no game join found";

        var (universeId, placeId, joinedAt) = parse.LastJoin.Value;
        var disconnected = parse.DisconnectAfterJoin is not null;

        var account = GetAccountName();
        var game = await GetGameInfoAsync(universeId);

        return
            $"roblox log: universe={universeId} place={placeId} joined={joinedAt:O} " +
            $"disconnected={disconnected} account={account ?? "?"} " +
            $"game={game?.Name ?? "?"} players={game?.Playing.ToString() ?? "?"} " +
            $"creator={game?.Creator ?? "?"} image={(game?.ImageUrl ?? "").Length > 0}";
    }

    /// <summary>
    /// Finds the last game join in the newest client log and makes sure the player did not
    /// disconnect from it afterwards.
    /// </summary>
    private (long UniverseId, long PlaceId, DateTimeOffset JoinedAt)? FindCurrentGameJoin()
    {
        var parse = ParseLog();
        return parse.LastJoin is not null && parse.DisconnectAfterJoin is null ? parse.LastJoin : null;
    }

    private sealed record LogParse(
        (long UniverseId, long PlaceId, DateTimeOffset JoinedAt)? LastJoin,
        DateTimeOffset? DisconnectAfterJoin);

    private LogParse ParseLog()
    {
        var logsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Roblox",
            "logs");

        if (!Directory.Exists(logsDirectory))
            return new LogParse(null, null);

        FileInfo? newest = null;
        try
        {
            newest = new DirectoryInfo(logsDirectory)
                .GetFiles("*_Player_*_last.log")
                .Where(f => !f.Name.Contains("CrashHandler", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch
        {
            return new LogParse(null, null);
        }

        if (newest is null)
            return new LogParse(null, null);

        string[] lines;
        try
        {
            // The file is written by a running client, so open it with shared access.
            using var stream = new FileStream(newest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            var content = reader.ReadToEnd();
            lines = content.Split('\n');
        }
        catch
        {
            return new LogParse(null, null);
        }

        (long UniverseId, long PlaceId, DateTimeOffset JoinedAt)? lastJoin = null;
        DateTimeOffset? disconnectAfterJoin = null;

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;

            var joinMatch = GameJoinPattern.Match(line);
            if (joinMatch.Success)
            {
                if (long.TryParse(joinMatch.Groups["place"].Value, out var place) &&
                    long.TryParse(joinMatch.Groups["universe"].Value, out var universe) &&
                    DateTimeOffset.TryParse(
                        joinMatch.Groups["ts"].Value,
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AssumeUniversal |
                        System.Globalization.DateTimeStyles.AdjustToUniversal,
                        out var joinedAt))
                {
                    lastJoin = (universe, place, joinedAt);
                    disconnectAfterJoin = null;
                }

                continue;
            }

            if (lastJoin is not null && disconnectAfterJoin is null)
            {
                var disconnectMatch = DisconnectPattern.Match(line);
                if (disconnectMatch.Success &&
                    DateTimeOffset.TryParse(
                        disconnectMatch.Groups["ts"].Value,
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AssumeUniversal |
                        System.Globalization.DateTimeStyles.AdjustToUniversal,
                        out var disconnectedAt) &&
                    disconnectedAt >= lastJoin.Value.JoinedAt)
                {
                    disconnectAfterJoin = disconnectedAt;
                }
            }
        }

        if (lastJoin is null)
            return new LogParse(null, null);

        return new LogParse(lastJoin, disconnectAfterJoin);
    }

    /// <summary>Reads the signed in Roblox account name from the client app storage.</summary>
    private string? GetAccountName()
    {
        if (_accountReadAt > DateTimeOffset.MinValue && DateTimeOffset.UtcNow - _accountReadAt < TimeSpan.FromMinutes(5))
            return _accountName;

        _accountReadAt = DateTimeOffset.UtcNow;

        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Roblox",
                "LocalStorage",
                "appStorage.json");

            if (!File.Exists(path))
                return _accountName;

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.TryGetProperty("Username", out var username))
                _accountName = username.GetString();

            return _accountName;
        }
        catch
        {
            return _accountName;
        }
    }

    /// <summary>Game name, creator, live player count and icon from the Roblox API.</summary>
    private async Task<RobloxGameInfo?> GetGameInfoAsync(long universeId)
    {
        var now = DateTimeOffset.UtcNow;

        if (_gameCache.TryGetValue(universeId, out var cached) && now - _lastGameRefresh < TimeSpan.FromSeconds(30))
            return cached;

        try
        {
            var gamesUrl = $"https://games.roblox.com/v1/games?universeIds={universeId}";
            using var request = new HttpRequestMessage(HttpMethod.Get, gamesUrl);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);

            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                return _gameCache.TryGetValue(universeId, out var stale) ? stale : null;

            var json = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(json);

            if (!document.RootElement.TryGetProperty("data", out var data) ||
                data.GetArrayLength() == 0)
            {
                return _gameCache.TryGetValue(universeId, out var stale) ? stale : null;
            }

            var game = data[0];
            var name = game.TryGetProperty("name", out var n) ? n.GetString() ?? "Roblox" : "Roblox";
            var playing = game.TryGetProperty("playing", out var p) && p.TryGetInt32(out var count) ? count : 0;

            var creator = "Unknown";
            if (game.TryGetProperty("creator", out var creatorElement) &&
                creatorElement.TryGetProperty("name", out var creatorName))
            {
                creator = creatorName.GetString() ?? "Unknown";
            }

            var rootPlaceId = game.TryGetProperty("rootPlaceId", out var rp) && rp.TryGetInt64(out var placeId)
                ? placeId
                : 0;

            var imageUrl = await GetThumbnailUrlAsync(universeId);

            var info = new RobloxGameInfo(name, creator, playing, imageUrl, universeId, rootPlaceId);
            _gameCache[universeId] = info;
            _lastGameRefresh = now;

            return info;
        }
        catch
        {
            return _gameCache.TryGetValue(universeId, out var stale) ? stale : null;
        }
    }

    private async Task<string> GetThumbnailUrlAsync(long universeId)
    {
        if (_thumbnailCache.TryGetValue(universeId, out var cached) &&
            DateTimeOffset.UtcNow - cached.At < TimeSpan.FromHours(6))
        {
            return cached.Url;
        }

        try
        {
            var url = $"https://thumbnails.roblox.com/v1/games/icons?universeIds={universeId}&size=420x420&format=Png&returnPolicy=PlaceHolder";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);

            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                return string.Empty;

            var json = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(json);

            if (document.RootElement.TryGetProperty("data", out var data) &&
                data.GetArrayLength() > 0 &&
                data[0].TryGetProperty("imageUrl", out var imageElement))
            {
                var imageUrl = imageElement.GetString() ?? string.Empty;
                if (!string.IsNullOrEmpty(imageUrl))
                {
                    _thumbnailCache[universeId] = (imageUrl, DateTimeOffset.UtcNow);
                    return imageUrl;
                }
            }
        }
        catch
        {
            // ignored
        }

        return string.Empty;
    }
}
