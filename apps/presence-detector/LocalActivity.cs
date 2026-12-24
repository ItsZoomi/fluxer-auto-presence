using System.Text.Json.Serialization;

namespace FluxerPresenceDetector;

internal sealed record LocalActivity
{
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "playing";

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("artist")]
    public string? Artist { get; init; }

    [JsonPropertyName("album")]
    public string? Album { get; init; }

    [JsonPropertyName("sourceApp")]
    public string? SourceApp { get; init; }

    [JsonPropertyName("startedAt")]
    public DateTimeOffset? StartedAt { get; init; }

    [JsonPropertyName("durationSeconds")]
    public double? DurationSeconds { get; init; }

    // ---- roblox specific ----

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

    [JsonPropertyName("emojiId")]
    public string? EmojiId { get; init; }

    // ---- discord rich presence specific ----

    /// <summary>The discord application id the presence was published under.</summary>
    [JsonPropertyName("appId")]
    public string? AppId { get; init; }

    /// <summary>The raw "details" line the client sent.</summary>
    [JsonPropertyName("details")]
    public string? Details { get; init; }

    /// <summary>The raw "state" line the client sent.</summary>
    [JsonPropertyName("state")]
    public string? State { get; init; }
}

internal sealed record LocalPresence
{
    [JsonPropertyName("updatedAt")]
    public DateTimeOffset UpdatedAt { get; init; }

    [JsonPropertyName("fluxerOpen")]
    public bool FluxerOpen { get; init; }

    [JsonPropertyName("activities")]
    public List<LocalActivity> Activities { get; init; } = new();
}
