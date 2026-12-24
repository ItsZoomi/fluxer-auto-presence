using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace FluxerPresenceDetector;

/// <summary>
/// Listens for Windows logoff / restart / shutdown (WM_QUERYENDSESSION / WM_ENDSESSION)
/// using a hidden top-level Win32 window and synchronously restores the user's saved Fluxer
/// status before Windows terminates running apps.
/// </summary>
internal static class ShutdownWatcher
{
    private const uint WM_QUERYENDSESSION = 0x0011;
    private const uint WM_ENDSESSION = 0x0016;

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSW
    {
        public uint style;
        public WndProcDelegate lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassW(ref WNDCLASSW lpWndClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    private static WndProcDelegate? _wndProcKeepAlive;
    private static int _restored;
    private static string _stateDir = string.Empty;
    private static string _apiBase = "https://web.fluxer.app/api";
    private static Action<string>? _log;

    public static void Start(string stateDir, string apiBase, Action<string> log)
    {
        _stateDir = stateDir;
        _apiBase = (apiBase ?? "https://web.fluxer.app/api").TrimEnd('/');
        _log = log;

        var thread = new Thread(RunMessageLoop)
        {
            IsBackground = true,
            Name = "FluxerShutdownWatcher",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private static void RunMessageLoop()
    {
        try
        {
            var hInstance = GetModuleHandleW(null);
            var className = "FluxerPresenceShutdownWatcher_" + Environment.ProcessId;
            _wndProcKeepAlive = WndProc;

            var wc = new WNDCLASSW
            {
                lpfnWndProc = _wndProcKeepAlive,
                hInstance = hInstance,
                lpszClassName = className,
            };

            RegisterClassW(ref wc);
            var hwnd = CreateWindowExW(
                0,
                className,
                "FluxerPresenceShutdownWatcher",
                0,
                0, 0, 0, 0,
                IntPtr.Zero, IntPtr.Zero, hInstance, IntPtr.Zero);

            if (hwnd == IntPtr.Zero)
                return;

            while (GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessageW(ref msg);
            }
        }
        catch (Exception ex)
        {
            _log?.Invoke($"shutdown-watcher error: {ex.Message}");
        }
    }

    private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_QUERYENDSESSION)
        {
            RestoreSavedStatusOnce("WM_QUERYENDSESSION");
            return new IntPtr(1);
        }

        if (msg == WM_ENDSESSION && wParam != IntPtr.Zero)
        {
            RestoreSavedStatusOnce("WM_ENDSESSION");
            return IntPtr.Zero;
        }

        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    public static void RestoreSavedStatusOnce(string reason)
    {
        if (Interlocked.Exchange(ref _restored, 1) != 0)
            return;

        try
        {
            var savedPath = Path.Combine(_stateDir, "saved-status.json");
            var envPath = Path.Combine(_stateDir, ".env");
            if (!File.Exists(savedPath) || !File.Exists(envPath))
                return;

            string? token = null;
            foreach (var line in File.ReadAllLines(envPath))
            {
                if (line.StartsWith("TOKEN=", StringComparison.OrdinalIgnoreCase))
                {
                    token = line["TOKEN=".Length..].Trim().Trim('"');
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(token))
                return;

            var payload = File.ReadAllText(savedPath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(payload))
                return;

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            using var req = new HttpRequestMessage(HttpMethod.Patch, $"{_apiBase}/v1/users/@me/settings")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            };
            req.Headers.TryAddWithoutValidation("Authorization", token);
            req.Headers.TryAddWithoutValidation("Origin", "https://fluxer.com");

            using var resp = http.Send(req);
            _log?.Invoke($"restored saved status on {reason}: HTTP {(int)resp.StatusCode}");

            try { File.Delete(savedPath); } catch { }
        }
        catch (Exception ex)
        {
            _log?.Invoke($"shutdown status restore failed: {ex.Message}");
        }
    }
}
