using System.Text.Json;

namespace FluxerPresenceDetector;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
    };

    private static string? _logFile;

    private static async Task<int> Main(string[] args)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var stateDirectory = Path.Combine(appData, "fluxer-rpc");

        var outputFile = GetArgument(args, "--output") ?? Path.Combine(stateDirectory, "local-activities.json");

        var configFile = GetArgument(args, "--config")
                         ?? Path.Combine(stateDirectory, "detector.json");

        if (!File.Exists(configFile))
        {
            var nextToExe = Path.Combine(AppContext.BaseDirectory, "detector.json");
            if (File.Exists(nextToExe))
                configFile = nextToExe;
        }

        var once = args.Contains("--once", StringComparer.OrdinalIgnoreCase);
        var dump = args.Contains("--dump", StringComparer.OrdinalIgnoreCase);
        var intervalMs = ParseInt(GetArgument(args, "--interval"), 1000);

        Mutex? instanceMutex = null;
        if (!once)
        {
            instanceMutex = new Mutex(true, @"Local\FluxerPresenceDetector_ItsZoomi", out var createdNew);
            if (!createdNew)
            {
                instanceMutex.Dispose();
                return 0;
            }
        }
        using var _mutexScope = instanceMutex;

        _logFile = GetArgument(args, "--log") ?? Path.Combine(stateDirectory, "detector.log");

        DiscordRpcBridge.Logger = Log;

        var config = DetectorConfig.Load(configFile);
        var tracker = new ActivityTracker(config);

        if (!once)
        {
            ShutdownWatcher.Start(stateDirectory, config.FluxerApiBase, Log);
        }

        var directory = Path.GetDirectoryName(outputFile);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        Log($"detector started -> {outputFile} (interval {intervalMs}ms)");

        while (true)
        {
            try
            {
                if (once)
                {
                    // Prime the CPU sampler so the first real detection has usage data.
                    _ = await tracker.DetectAsync(false);
                    await Task.Delay(1200);
                }

                var presence = await tracker.DetectAsync(dump);
                WriteAtomically(outputFile, presence);

                if (once)
                {
                    Log(JsonSerializer.Serialize(presence, JsonOptions));
                    return 0;
                }
            }
            catch (Exception ex)
            {
                Log($"detection error: {ex.Message}");
            }

            await Task.Delay(intervalMs);
        }
    }

    private static void WriteAtomically(string path, LocalPresence presence)
    {
        var json = JsonSerializer.Serialize(presence, JsonOptions);
        var temp = path + ".tmp";

        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    private static string? GetArgument(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }

        return null;
    }

    private static int ParseInt(string? value, int fallback)
    {
        return int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;
    }

    private static void Log(string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";

        if (_logFile is not null)
        {
            try
            {
                var directory = Path.GetDirectoryName(_logFile);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                File.AppendAllText(_logFile, line + Environment.NewLine);
            }
            catch
            {
                // logging must never break the detector
            }
        }

        Console.WriteLine(line);
    }
}
