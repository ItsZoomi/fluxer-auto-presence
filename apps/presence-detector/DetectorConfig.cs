using System.Text.Json;

namespace FluxerPresenceDetector;

/// <summary>User editable overrides for the detector. All fields are optional.</summary>
internal sealed class DetectorConfig
{
    public List<string> ExtraGames { get; set; } = new();
    public Dictionary<string, string> ExtraCodingApps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ExtraBrowsers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Ignore { get; set; } = new();
    public List<string> ExtraSteamRoots { get; set; } = new();

    /// <summary>Fluxer server id that receives the roblox game icons as custom emojis.</summary>
    public string FluxerGuildId { get; set; } = string.Empty;

    /// <summary>Fluxer api base url used for the emoji uploads.</summary>
    public string FluxerApiBase { get; set; } = "https://web.fluxer.app/api";

    /// <summary>Optional Wispbyte Emoji Bot HTTP URL (e.g. http://host:port) for shared emoji uploads.</summary>
    public string EmojiBotUrl { get; set; } = string.Empty;

    /// <summary>Optional API key for the Wispbyte Emoji Bot (sent in X-API-Key header).</summary>
    public string EmojiBotSecret { get; set; } = string.Empty;

    public static DetectorConfig Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new DetectorConfig();

            var json = File.ReadAllText(path);
            var config = JsonSerializer.Deserialize<DetectorConfig>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });

            if (config is null)
                return new DetectorConfig();

            // The deserializer creates plain dictionaries; rebuild them so lookups stay
            // case insensitive like the built in catalog.
            config.ExtraCodingApps = new Dictionary<string, string>(config.ExtraCodingApps, StringComparer.OrdinalIgnoreCase);
            config.ExtraBrowsers = new Dictionary<string, string>(config.ExtraBrowsers ?? new(), StringComparer.OrdinalIgnoreCase);
            config.ExtraGames ??= new List<string>();
            config.Ignore ??= new List<string>();
            config.ExtraSteamRoots ??= new List<string>();

            return config;
        }
        catch
        {
            return new DetectorConfig();
        }
    }
}
