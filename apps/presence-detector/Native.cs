using System.Runtime.InteropServices;
using System.Text;

namespace FluxerPresenceDetector;

/// <summary>Low level Win32 helpers used to enumerate processes and their top level windows.</summary>
internal static class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;

        public long ToLong() => ((long)dwHighDateTime << 32) | dwLowDateTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(IntPtr hProcess, out FILETIME lpCreationTime, out FILETIME lpExitTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

    private const uint TH32CS_SNAPPROCESS = 0x00000002;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint GW_OWNER = 4;

    public sealed record ProcessInfo(uint Id, string Name, string? Path, long CpuMs);

    public sealed record WindowInfo(IntPtr Handle, uint ProcessId, string Title, int Width, int Height, bool HasOwner);

    /// <summary>All running processes with their full image path when it can be read.</summary>
    public static List<ProcessInfo> EnumerateProcesses()
    {
        var result = new List<ProcessInfo>();
        var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == new IntPtr(-1))
            return result;

        try
        {
            var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            if (!Process32FirstW(snapshot, ref entry))
                return result;

            do
            {
                var name = entry.szExeFile ?? string.Empty;
                var info = ReadProcessInfo(entry.th32ProcessID);
                result.Add(new ProcessInfo(entry.th32ProcessID, name, info?.Path, info?.CpuMs ?? 0));
            } while (Process32NextW(snapshot, ref entry));
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return result;
    }

    /// <summary>Reads the image path and the accumulated CPU time of a process.</summary>
    private static (string? Path, long CpuMs)? ReadProcessInfo(uint pid)
    {
        var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero)
            return null;

        try
        {
            var size = 1024u;
            var sb = new StringBuilder((int)size);
            var path = QueryFullProcessImageNameW(handle, 0, sb, ref size) ? sb.ToString() : null;

            long cpuMs = 0;
            if (GetProcessTimes(handle, out _, out _, out var kernel, out var user))
            {
                // FILETIME is expressed in 100 nanosecond units.
                cpuMs = (kernel.ToLong() + user.ToLong()) / 10_000;
            }

            return (path, cpuMs);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    /// <summary>Visible top level windows that own no other window (i.e. real app windows).</summary>
    public static List<WindowInfo> EnumerateTopLevelWindows()
    {
        var windows = new List<WindowInfo>();

        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd))
                return true;

            var owner = GetWindow(hWnd, GW_OWNER);
            if (owner != IntPtr.Zero)
                return true;

            GetWindowThreadProcessId(hWnd, out var pid);

            var sb = new StringBuilder(512);
            var len = GetWindowTextW(hWnd, sb, sb.Capacity);
            if (len <= 0)
                return true;

            GetWindowRect(hWnd, out var rect);
            var width = rect.Right - rect.Left;
            var height = rect.Bottom - rect.Top;

            windows.Add(new WindowInfo(hWnd, pid, sb.ToString(), width, height, owner != IntPtr.Zero));
            return true;
        }, IntPtr.Zero);

        return windows;
    }

    public static uint ProcessIdOfForegroundWindow() => GetWindowThreadProcessId(GetForegroundWindow(), out var pid) != 0 ? pid : 0;

    public static string ClassNameOf(IntPtr hWnd)
    {
        var sb = new StringBuilder(256);
        var len = GetClassNameW(hWnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString() : string.Empty;
    }
}
