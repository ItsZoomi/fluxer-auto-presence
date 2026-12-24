using System.Text;
using System.Text.Json;

namespace FluxerPresenceDetector;

/// <summary>
/// Mirrors game icons into Fluxer as custom emojis, because a Fluxer presence can only show an
/// image through a custom emoji.
///
/// Supports two backends:
/// 1. Wispbyte Emoji Bot HTTP API (emojiBotUrl) - delegates uploads to a hosted bot in the shared emoji server.
/// 2. Direct Fluxer guild upload (fluxerGuildId + user token) - uploads directly to a personal server.
/// </summary>
internal sealed class FluxerEmojiUploader
{
    private readonly HttpClient _http;
    private readonly string _guildId;
    private readonly string _token;
    private readonly string _apiBase;
    private readonly string _botUrl;
    private readonly string _botSecret;
    private readonly string _cachePath;

    private Dictionary<string, string> _map = new();
    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;

    public FluxerEmojiUploader(
        string guildId,
        string token,
        string apiBase,
        string cachePath,
        string botUrl = "",
        string botSecret = "")
    {
        _guildId = guildId?.Trim() ?? string.Empty;
        _token = token?.Trim() ?? string.Empty;
        _apiBase = (apiBase ?? "https://web.fluxer.app/api").TrimEnd('/');
        _botUrl = (botUrl ?? string.Empty).Trim().TrimEnd('/');
        _botSecret = botSecret?.Trim() ?? string.Empty;
        _cachePath = cachePath;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
    }

    private bool UsesBot => !string.IsNullOrWhiteSpace(_botUrl);

    public bool Enabled =>
        UsesBot || (!string.IsNullOrWhiteSpace(_guildId) && !string.IsNullOrWhiteSpace(_token));

    /// <summary>Returns the fluxer emoji id for an image URL, uploading it when needed.</summary>
    public async Task<string?> GetEmojiAsync(string key, string imageUrl, string displayName)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(imageUrl) || string.IsNullOrWhiteSpace(key))
            return null;

        LoadCache();

        if (_map.TryGetValue(key, out var existing))
            return existing;

        try
        {
            if (UsesBot)
                return await RequestBotUploadAsync(key, displayName, imageUrl: imageUrl, imageBase64: null);

            var imageBytes = await DownloadAsync(imageUrl);
            if (imageBytes is null || imageBytes.Length == 0)
                return null;

            return await UploadDirectAsync(key, imageBytes, displayName);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  emoji     upload error: {ex.Message}");
            return null;
        }
    }

    /// <summary>Returns the fluxer emoji id for a local image file, uploading it when needed.</summary>
    public async Task<string?> GetEmojiFromFileAsync(string key, string filePath, string displayName)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(filePath))
            return null;

        LoadCache();

        if (_map.TryGetValue(key, out var existing))
            return existing;

        try
        {
            if (!File.Exists(filePath))
                return null;

            var imageBytes = await File.ReadAllBytesAsync(filePath);
            if (imageBytes.Length == 0)
                return null;

            if (UsesBot)
            {
                return await RequestBotUploadAsync(
                    key,
                    displayName,
                    imageUrl: null,
                    imageBase64: Convert.ToBase64String(imageBytes));
            }

            return await UploadDirectAsync(key, imageBytes, displayName);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  emoji     upload error: {ex.Message}");
            return null;
        }
    }

    private async Task<string?> RequestBotUploadAsync(
        string key,
        string displayName,
        string? imageUrl,
        string? imageBase64)
    {
        var body = JsonSerializer.Serialize(new
        {
            key,
            displayName,
            imageUrl,
            imageBase64,
        });

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_botUrl}/emoji")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(_botSecret))
            request.Headers.TryAddWithoutValidation("X-API-Key", _botSecret);

        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"  emoji     bot upload failed: {(int)response.StatusCode}");
            return null;
        }

        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("emojiId", out var idElement))
            return null;

        var emojiId = idElement.GetString();
        if (string.IsNullOrWhiteSpace(emojiId))
            return null;

        _map[key] = emojiId;
        SaveCache();
        return emojiId;
    }

    private async Task<string?> UploadDirectAsync(string key, byte[] imageBytes, string displayName)
    {
        var name = BuildEmojiName(displayName, key);
        var dataUri = "data:image/png;base64," + Convert.ToBase64String(imageBytes);
        var body = JsonSerializer.Serialize(new { name, image = dataUri });

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_apiBase}/v1/guilds/{_guildId}/emojis")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", _token);
        request.Headers.TryAddWithoutValidation("Origin", "https://fluxer.com");

        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"  emoji     upload failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return null;
        }

        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("id", out var idElement))
            return null;

        var emojiId = idElement.GetString();
        if (string.IsNullOrWhiteSpace(emojiId))
            return null;

        _map[key] = emojiId;
        SaveCache();

        return emojiId;
    }

    private async Task<byte[]?> DownloadAsync(string url)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", "FluxerPresenceDetector/1.0");

            using var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                return null;

            return await response.Content.ReadAsByteArrayAsync();
        }
        catch
        {
            return null;
        }
    }

    private static string BuildEmojiName(string displayName, string key)
    {
        var cleaned = new string(displayName
            .ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_')
            .ToArray())
            .Trim('_');

        if (cleaned.Length < 2)
            cleaned = "game";

        var suffix = StableHash(key);
        var maxBase = 32 - suffix.Length - 1;
        if (cleaned.Length > maxBase)
            cleaned = cleaned[..Math.Max(maxBase, 2)];

        return $"{cleaned}_{suffix}";
    }

    private static string StableHash(string value)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var c in value)
            {
                hash ^= c;
                hash *= 16777619u;
            }

            return hash.ToString("x8");
        }
    }

    private void LoadCache()
    {
        if (DateTimeOffset.UtcNow - _loadedAt < TimeSpan.FromMinutes(30) && _map.Count > 0)
            return;

        _loadedAt = DateTimeOffset.UtcNow;

        try
        {
            if (!File.Exists(_cachePath))
                return;

            using var document = JsonDocument.Parse(File.ReadAllText(_cachePath));
            var map = new Dictionary<string, string>();

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                    map[property.Name] = property.Value.GetString() ?? string.Empty;
            }

            _map = map;
        }
        catch
        {
            // ignored
        }
    }

    private void SaveCache()
    {
        try
        {
            var json = JsonSerializer.Serialize(_map);
            var temp = _cachePath + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, _cachePath, overwrite: true);
        }
        catch
        {
            // ignored
        }
    }
}
