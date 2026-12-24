using Windows.Media.Control;

namespace FluxerPresenceDetector;

internal sealed record MediaInfo(
    string Title,
    string Artist,
    string Album,
    string SourceApp,
    DateTimeOffset? StartedAt,
    double? DurationSeconds);

/// <summary>
/// Reads the current media session through the Global System Media Transport Controls API.
/// This covers every player that implements the Windows media session contract (Spotify, VLC,
/// foobar2000, AIMP, browsers, the Xbox music app, ...).
/// </summary>
internal sealed class MediaSessionDetector
{
    /// <summary>Lists every registered media session, used for diagnostics.</summary>
    public async Task<List<string>> ListSessionsAsync()
    {
        var result = new List<string>();

        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            foreach (var session in manager.GetSessions())
            {
                var info = session.GetPlaybackInfo();
                var props = await session.TryGetMediaPropertiesAsync();
                result.Add(
                    $"{session.SourceAppUserModelId} | status={info?.PlaybackStatus} | " +
                    $"title='{props?.Title}' artist='{props?.Artist}' props={(props is null ? "null" : "ok")}");
            }
        }
        catch (Exception ex)
        {
            result.Add("error: " + ex.Message);
        }

        return result;
    }

    public async Task<MediaInfo?> GetCurrentAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var sessions = manager.GetSessions();
            if (sessions.Count == 0)
                return null;

            GlobalSystemMediaTransportControlsSession? best = null;
            foreach (var session in sessions)
            {
                var info = session.GetPlaybackInfo();
                if (info is null)
                    continue;

                if (info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    best = session;
                    break;
                }

                best ??= session;
            }

            if (best is null)
                return null;

            var playback = best.GetPlaybackInfo();
            if (playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            {
                // Everything is paused or stopped - treat it as "not listening".
                return null;
            }

            var properties = await best.TryGetMediaPropertiesAsync();
            var sourceApp = FriendlyAppName(best.SourceAppUserModelId);
            var title = properties?.Title?.Trim();

            if (string.IsNullOrWhiteSpace(title))
            {
                // Some players register a session without publishing track metadata.
                // Fall back to the application name so the activity is still visible.
                title = sourceApp;
            }

            var timeline = best.GetTimelineProperties();
            DateTimeOffset? startedAt = null;
            double? duration = null;

            if (timeline.Position > TimeSpan.Zero)
                startedAt = DateTimeOffset.UtcNow - timeline.Position;

            var span = timeline.MaxSeekTime - timeline.MinSeekTime;
            if (span > TimeSpan.Zero)
                duration = span.TotalSeconds;

            var artist = !string.IsNullOrWhiteSpace(properties?.Artist)
                ? properties!.Artist
                : properties?.AlbumArtist;

            return new MediaInfo(
                Title: title,
                Artist: (artist ?? string.Empty).Trim(),
                Album: (properties?.AlbumTitle ?? string.Empty).Trim(),
                SourceApp: sourceApp,
                StartedAt: startedAt,
                DurationSeconds: duration);
        }
        catch (Exception)
        {
            // GSMTC can throw when no player is registered; that simply means no music.
            return null;
        }
    }

    private static string FriendlyAppName(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid))
            return "Media";

        var lower = aumid.ToLowerInvariant();

        if (lower.Contains("spotify")) return "Spotify";
        if (lower.Contains("vlc")) return "VLC";
        if (lower.Contains("foobar")) return "foobar2000";
        if (lower.Contains("aimp")) return "AIMP";
        if (lower.Contains("chrome")) return "Google Chrome";
        if (lower.Contains("msedge") || lower.Contains("edge")) return "Microsoft Edge";
        if (lower.Contains("firefox")) return "Firefox";
        if (lower.Contains("zen")) return "Zen Browser";
        if (lower.Contains("brave")) return "Brave";
        if (lower.Contains("opera")) return "Opera";
        if (lower.Contains("vivaldi")) return "Vivaldi";
        if (lower.Contains("arc")) return "Arc";
        if (lower.Contains("waterfox")) return "Waterfox";
        if (lower.Contains("librewolf")) return "LibreWolf";
        if (lower.Contains("floorp")) return "Floorp";
        if (lower.Contains("thorium")) return "Thorium";
        if (lower.Contains("media.player")) return "Media Player";
        if (lower.Contains("potplayer")) return "PotPlayer";
        if (lower.Contains("mpv")) return "mpv";
        if (lower.Contains("musicbee")) return "MusicBee";
        if (lower.Contains("deezer")) return "Deezer";
        if (lower.Contains("tidal")) return "TIDAL";
        if (lower.Contains("youtube")) return "YouTube";

        var name = aumid;
        var separator = name.LastIndexOfAny(new[] { '!', '_', '\\' });
        if (separator >= 0 && separator < name.Length - 1)
            name = name[(separator + 1)..];

        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];

        return string.IsNullOrWhiteSpace(name) ? "Media" : name;
    }
}
