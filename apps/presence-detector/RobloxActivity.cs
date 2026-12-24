using System.Text.Json.Serialization;

namespace FluxerPresenceDetector;

/// <summary>Details about the Roblox game the user is currently in.</summary>
internal sealed record RobloxGameInfo(
    string Name,
    string Creator,
    int Playing,
    string ImageUrl,
    long UniverseId,
    long PlaceId);

internal sealed class RobloxActivity
{
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "roblox";

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("creator")]
    public string? Creator { get; init; }

    [JsonPropertyName("players")]
    public int? Players { get; init; }

    [JsonPropertyName("account")]
    public string? Account { get; init; }

    [JsonPropertyName("universeId")]
    public long? UniverseId { get; init; }

    [JsonPropertyName("placeId")]
    public long? PlaceId { get; init; }

    [JsonPropertyName("imageUrl")]
    public string? ImageUrl { get; init; }

    /// <summary>Fluxer custom emoji (snowflake) that mirrors the game icon, when one exists.</summary>
    [JsonPropertyName("emojiId")]
    public string? EmojiId { get; init; }

    [JsonPropertyName("startedAt")]
    public DateTimeOffset? StartedAt { get; init; }
}
