using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace FluxerPresenceDetector;

/// <summary>A rich presence published by a Discord RPC client (a game, usually).</summary>
internal sealed record DiscordRpcActivity
{
    public int Pid { get; init; }
    public string AppId { get; init; } = string.Empty;
    public string? Details { get; init; }
    public string? State { get; init; }
    public string? LargeImage { get; init; }
    public string? SmallImage { get; init; }
    public string? LargeText { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>The most descriptive line the client sent.</summary>
    public string? BestLine =>
        !string.IsNullOrWhiteSpace(State) ? State :
        !string.IsNullOrWhiteSpace(Details) ? Details : null;
}

/// <summary>
/// Hosts the "discord-ipc-N" named pipe that Discord RPC clients connect to and reads the
/// rich presence they publish.
///
/// Discord itself does not have to be installed: a client only needs the pipe to exist. That
/// makes this a drop in replacement for the real Discord local ipc server, which means games
/// that ship their own rich presence (Voiid Chronicles, for example) can be mirrored into
/// Fluxer without running Discord at all.
///
/// The wire format is the one used by discord-rpc:
///   [opcode:uint32 little endian][length:uint32 little endian][payload bytes]
/// </summary>
internal sealed class DiscordRpcBridge : IDisposable
{
    /// <summary>Where the bridge reports what it sees. Set by the program entry point.</summary>
    public static Action<string>? Logger { get; set; }

    private static void Log(string message) => Logger?.Invoke(message);

    private const string PipeName = "discord-ipc-0";

    /// <summary>Same limit the discord-rpc library uses for a single frame.</summary>
    private const int MaxFrameSize = 64 * 1024;

    private const uint OpHandshake = 0;
    private const uint OpFrame = 1;
    private const uint OpClose = 2;
    private const uint OpPing = 3;
    private const uint OpPong = 4;

    /// <summary>How long a presence survives after the client disconnected (seconds).</summary>
    private const int GraceSeconds = 20;

    private const string ReadyPayload =
        """{"cmd":"DISPATCH","evt":"READY","data":{"v":1,"config":{"cdn_host":"cdn.discordapp.com","api_endpoint":"//discord.com/api","environment":"production"},"user":{"id":"0","username":"fluxer","discriminator":"0000","avatar":null,"bot":false,"flags":0,"premium_type":0}}}""";

    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();

    /// <summary>The presence of every connected client, keyed by connection id.</summary>
    private readonly Dictionary<int, DiscordRpcActivity> _byConnection = new();

    private int _nextConnectionId;
    private DiscordRpcActivity? _current;
    private DateTimeOffset _disconnectedAt = DateTimeOffset.MinValue;
    private Task? _listener;

    public bool Hosting { get; private set; }

    /// <summary>Set when the bridge could not start, so the log can explain why.</summary>
    public string? DisabledReason { get; private set; }

    public DiscordRpcBridge()
    {
        if (PipeAlreadyOwned())
        {
            DisabledReason = "another process already owns the discord-ipc pipe (Discord is running)";
            return;
        }

        Hosting = true;
        _listener = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    /// <summary>The activity the client published most recently, if it is still fresh.</summary>
    public DiscordRpcActivity? Current
    {
        get
        {
            lock (_gate)
            {
                if (_current is null)
                    return null;

                if (_disconnectedAt != DateTimeOffset.MinValue &&
                    DateTimeOffset.UtcNow - _disconnectedAt > TimeSpan.FromSeconds(GraceSeconds))
                {
                    return null;
                }

                return _current;
            }
        }
    }

    /// <summary>Picks the freshest presence of all connected clients.</summary>
    private void RefreshCurrent()
    {
        lock (_gate)
        {
            DiscordRpcActivity? newest = null;

            foreach (var activity in _byConnection.Values)
            {
                if (newest is null || activity.UpdatedAt > newest.UpdatedAt)
                    newest = activity;
            }

            _current = newest;
            _disconnectedAt = newest is null ? DateTimeOffset.UtcNow : DateTimeOffset.MinValue;
        }
    }

    /// <summary>
    /// Checks whether somebody else already hosts the pipe. If Discord is running we stay out
    /// of the way instead of fighting it for the client connections.
    /// </summary>
    private static bool PipeAlreadyOwned()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            client.Connect(200);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task ListenLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream server;
            try
            {
                // More than one instance so a second client (the game reconnecting while the
                // old connection is still around) does not get locked out.
                server = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    4096,
                    4096);
            }
            catch (Exception ex)
            {
                Log($"discord   cannot create the pipe: {ex.Message}");
                await Task.Delay(1000, CancellationToken.None).ConfigureAwait(false);
                continue;
            }

            try
            {
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                Log("discord   client connected");
            }
            catch (OperationCanceledException)
            {
                server.Dispose();
                return;
            }
            catch (Exception ex)
            {
                server.Dispose();
                Log($"discord   connect failed: {ex.Message}");
                continue;
            }

            // Hand the connection over and immediately listen for the next one.
            var client = server;
            _ = Task.Run(async () =>
            {
                try
                {
                    await HandleClientAsync(client, cancellationToken).ConfigureAwait(false);
                    Log("discord   client disconnected");
                }
                finally
                {
                    client.Dispose();
                }
            }, CancellationToken.None);
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
    {
        string appId = string.Empty;
        var connectionId = Interlocked.Increment(ref _nextConnectionId);

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var (opcode, payload) = await ReadFrameAsync(server, cancellationToken).ConfigureAwait(false);

                switch (opcode)
                {
                    case OpHandshake:
                    {
                        appId = ReadHandshakeClientId(payload);
                        Log($"discord   handshake from app {appId}");
                        await WriteFrameAsync(server, OpFrame, Encoding.UTF8.GetBytes(ReadyPayload), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    }

                    case OpFrame:
                    {
                        Log($"discord   frame {Encoding.UTF8.GetString(payload)}");
                        ApplyFrame(connectionId, appId, payload);
                        break;
                    }

                    case OpPing:
                        await WriteFrameAsync(server, OpPong, payload, cancellationToken).ConfigureAwait(false);
                        break;

                    case OpPong:
                        break;

                    case OpClose:
                    default:
                        return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
        catch (IOException)
        {
            // the client went away
        }
        catch (Exception ex)
        {
            Log($"discord   client error: {ex.Message}");
        }
        finally
        {
            lock (_gate)
            {
                _byConnection.Remove(connectionId);
            }

            RefreshCurrent();
        }
    }

    private void ApplyFrame(int connectionId, string appId, byte[] payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;

            if (!root.TryGetProperty("cmd", out var cmdElement) ||
                cmdElement.GetString() is not { } cmd)
            {
                return;
            }

            if (cmd != "SET_ACTIVITY")
                return;

            if (!root.TryGetProperty("args", out var args) ||
                !args.TryGetProperty("activity", out var activity) ||
                activity.ValueKind == JsonValueKind.Null)
            {
                // An empty activity clears the presence.
                lock (_gate)
                {
                    _byConnection.Remove(connectionId);
                }

                RefreshCurrent();
                return;
            }

            var pid = args.TryGetProperty("pid", out var pidElement) && pidElement.TryGetInt32(out var parsedPid)
                ? parsedPid
                : 0;

            var details = GetString(activity, "details");
            var state = GetString(activity, "state");
            var largeImage = GetAssetKey(activity, "large_image");
            var smallImage = GetAssetKey(activity, "small_image");
            var largeText = GetString(activity, "large_text");

            DateTimeOffset? startedAt = null;
            if (activity.TryGetProperty("timestamps", out var timestamps) &&
                timestamps.TryGetProperty("start", out var startElement) &&
                startElement.TryGetInt64(out var startUnix))
            {
                // Discord sends milliseconds, some engines send seconds.
                if (startUnix < 100_000_000_000L)
                    startUnix *= 1000;

                var candidate = DateTimeOffset.FromUnixTimeMilliseconds(startUnix);
                var now = DateTimeOffset.UtcNow;

                // A stale or broken timestamp would turn into a silly timer, so it is dropped.
                if (candidate <= now.AddMinutes(5) && candidate >= now.AddDays(-1))
                    startedAt = candidate;
            }

            var presence = new DiscordRpcActivity
            {
                Pid = pid,
                AppId = appId,
                Details = details,
                State = state,
                LargeImage = largeImage,
                SmallImage = smallImage,
                LargeText = largeText,
                StartedAt = startedAt,
                UpdatedAt = DateTimeOffset.UtcNow,
            };

            lock (_gate)
            {
                _byConnection[connectionId] = presence;
            }

            RefreshCurrent();

            Log($"discord   presence from pid {pid}: '{details}' / '{state}' app {appId}");
        }
        catch (Exception ex)
        {
            Log($"discord   frame error: {ex.Message}");
        }
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        return null;
    }

    private static string? GetAssetKey(JsonElement element, string name)
    {
        if (!element.TryGetProperty("assets", out var assets))
            return null;

        return GetString(assets, name);
    }

    private static string ReadHandshakeClientId(byte[] payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            if (document.RootElement.TryGetProperty("client_id", out var clientId) &&
                clientId.ValueKind == JsonValueKind.String)
            {
                return clientId.GetString() ?? string.Empty;
            }
        }
        catch
        {
            // ignored
        }

        return string.Empty;
    }

    private static async Task<(uint Opcode, byte[] Payload)> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[8];
        await ReadExactAsync(stream, header, cancellationToken).ConfigureAwait(false);

        var opcode = BitConverter.ToUInt32(header, 0);
        var length = BitConverter.ToUInt32(header, 4);

        if (length > MaxFrameSize)
            throw new InvalidDataException($"frame too large: {length}");

        var payload = new byte[length];
        if (length > 0)
            await ReadExactAsync(stream, payload, cancellationToken).ConfigureAwait(false);

        return (opcode, payload);
    }

    private static async Task ReadExactAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset), cancellationToken).ConfigureAwait(false);
            if (read <= 0)
                throw new EndOfStreamException("pipe closed");

            offset += read;
        }
    }

    private static async Task WriteFrameAsync(Stream stream, uint opcode, byte[] payload, CancellationToken cancellationToken)
    {
        var buffer = new byte[8 + payload.Length];
        BitConverter.GetBytes(opcode).CopyTo(buffer, 0);
        BitConverter.GetBytes((uint)payload.Length).CopyTo(buffer, 4);
        payload.CopyTo(buffer, 8);

        await stream.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _cts.Cancel();

        try
        {
            _listener?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // ignored
        }

        _cts.Dispose();
    }
}
