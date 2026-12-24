using System.Text.RegularExpressions;

namespace FluxerPresenceDetector;

/// <summary>
/// Reads the Steam installation and library folders, and maps running executables back to the
/// real game name using the app manifests.
/// </summary>
internal sealed class SteamLibrary
{
    private sealed record SteamGame(string InstallDir, string Name);

    private readonly Dictionary<string, SteamGame> _gamesByDirectory = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _libraryRoots = new();
    private DateTime _loadedAt = DateTime.MinValue;
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);

    private readonly List<string> _extraRoots;

    public SteamLibrary(IEnumerable<string>? extraRoots = null)
    {
        _extraRoots = extraRoots?.Where(r => !string.IsNullOrWhiteSpace(r)).ToList() ?? new List<string>();
    }

    public bool IsAvailable => _libraryRoots.Count > 0;

    public int LibraryCount => _libraryRoots.Count;

    public int GameCount => _gamesByDirectory.Count;

    /// <summary>Reloads the Steam manifests when they are stale.</summary>
    public void RefreshIfStale()
    {
        if (DateTime.UtcNow - _loadedAt < RefreshInterval)
            return;

        _loadedAt = DateTime.UtcNow;
        _gamesByDirectory.Clear();
        _libraryRoots.Clear();

        foreach (var root in FindSteamRoots(_extraRoots))
        {
            if (!_libraryRoots.Contains(root))
                _libraryRoots.Add(root);

            foreach (var library in ReadLibraryFolders(root))
            {
                if (!_libraryRoots.Contains(library))
                    _libraryRoots.Add(library);
            }
        }

        foreach (var library in _libraryRoots)
        {
            var steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps))
                continue;

            foreach (var manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
            {
                try
                {
                    var text = File.ReadAllText(manifest);
                    var name = ReadVdfValue(text, "name");
                    var installDir = ReadVdfValue(text, "installdir");
                    if (string.IsNullOrWhiteSpace(installDir))
                        continue;

                    var full = Path.Combine(steamApps, "common", installDir);
                    var gameName = string.IsNullOrWhiteSpace(name) ? installDir : name;
                    if (IsNonGame(installDir, gameName))
                        continue;

                    _gamesByDirectory[full.TrimEnd('\\')] = new SteamGame(full, gameName);
                }
                catch
                {
                    // A broken manifest must never stop the detector.
                }
            }
        }
    }

    private static readonly string[] NonGameInstallDirs =
    {
        "Steamworks Shared",
        "Steamworks Common Redistributables",
        "Steam Linux Runtime",
        "SteamVR",
        "Proton",
        "Steam Controller Configs",
        "Steam Controller Configs Workshop",
        "wallpaper_engine",
        "SteamVR Workshop",
    };

    private static readonly string[] NonGameNameFragments =
    {
        "Steamworks",
        "Steam Linux Runtime",
        "Proton",
        "Wallpaper Engine",
        "Lossless Scaling",
        "Steam Controller",
    };

    private static bool IsNonGame(string installDir, string name)
    {
        if (NonGameInstallDirs.Any(d => d.Equals(installDir, StringComparison.OrdinalIgnoreCase)))
            return true;

        return NonGameNameFragments.Any(f => name.Contains(f, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>All known Steam games, for diagnostics.</summary>
    public IEnumerable<(string Directory, string Name)> Games => _gamesByDirectory.Select(e => (e.Key, e.Value.Name));

    /// <summary>Returns the Steam game name for a process path, or null when it is not a Steam game.</summary>
    public string? ResolveGame(string? processPath)
    {
        if (string.IsNullOrWhiteSpace(processPath))
            return null;

        foreach (var (dir, game) in _gamesByDirectory)
        {
            if (processPath.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase))
                return game.Name;
        }

        return null;
    }

    private static IEnumerable<string> FindSteamRoots(IEnumerable<string> extraRoots)
    {
        var roots = new List<string>(extraRoots);

        void AddFromRegistry(string key, string valueName)
        {
            try
            {
                using var reg = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key);
                var value = reg?.GetValue(valueName) as string;
                if (!string.IsNullOrWhiteSpace(value))
                    roots.Add(value);
            }
            catch
            {
                // Registry access can fail in restricted environments.
            }
        }

        AddFromRegistry(@"Software\Valve\Steam", "SteamPath");
        AddFromRegistry(@"Software\Valve\Steam", "SteamExe");

        try
        {
            using var reg = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
            var value = reg?.GetValue("InstallPath") as string;
            if (!string.IsNullOrWhiteSpace(value))
                roots.Add(value);
        }
        catch
        {
            // ignored
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        roots.Add(Path.Combine(programFiles, "Steam"));
        roots.Add(Path.Combine(programFilesX86, "Steam"));

        return roots
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Replace('/', '\\').TrimEnd('\\'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(r => Directory.Exists(r))
            .ToList();
    }

    private static IEnumerable<string> ReadLibraryFolders(string steamRoot)
    {
        var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf))
            yield break;

        string text;
        try
        {
            text = File.ReadAllText(vdf);
        }
        catch
        {
            yield break;
        }

        foreach (Match match in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase))
        {
            var path = match.Groups[1].Value.Replace("\\\\", "\\").Replace('/', '\\').TrimEnd('\\');
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                yield return path;
        }
    }

    private static string? ReadVdfValue(string text, string key)
    {
        var match = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }
}
