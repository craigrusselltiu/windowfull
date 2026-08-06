using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

const long WsCaption = 0x00C00000L;
var repoRoot = FindRepoRoot();
var artifacts = Path.Combine(repoRoot, "artifacts");
var extension = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Programs",
    "Windowfull",
    "extension");
var chrome = FindChrome();
var profile = Path.Combine(Path.GetTempPath(), $"windowfull-e2e-{Guid.NewGuid():N}");
Directory.CreateDirectory(profile);

Process? chromeProcess = null;
var succeeded = false;

try
{
    var bootstrap = StartChrome(chrome, extension, profile, "about:blank");
    WaitForChromeWindow(bootstrap, TimeSpan.FromSeconds(15));
    Thread.Sleep(3000);
    StopChrome(bootstrap);
    Thread.Sleep(1000);

    var initialNativeIds = Process.GetProcessesByName("Windowfull.Native").Select(process => process.Id).ToHashSet();
    chromeProcess = StartChrome(
        chrome,
        extension,
        profile,
        "chrome-extension://jiaciipfmjgneklofnfkfghhbdiogddn/e2e.html");
    var handle = WaitForChromeWindow(chromeProcess, TimeSpan.FromSeconds(15));
    var normalStyle = Native.GetWindowLongPtr(handle, -16).ToInt64();
    Require((normalStyle & WsCaption) != 0, "The starting Chrome window did not have WS_CAPTION.");

    var entered = WaitUntil(() =>
    {
        handle = FindChromeWindow(chromeProcess.Id);
        return handle != 0 && (Native.GetWindowLongPtr(handle, -16).ToInt64() & WsCaption) == 0;
    }, TimeSpan.FromSeconds(10));
    Require(entered, "Windowfull did not remove WS_CAPTION after Ctrl+Shift+F.");
    var rootBounds = GetWindowBounds(handle);
    var contentRegion = GetRegionBounds(handle);
    Require(contentRegion.Top >= 20, "Windowfull did not crop Chrome's painted title strip.");
    Require(
        contentRegion.Left > 0
        && contentRegion.Right < rootBounds.Width
        && contentRegion.Bottom < rootBounds.Height,
        "Windowfull did not crop Chrome's remaining frame edges.");
    Thread.Sleep(200);
    CaptureWindow(handle, Path.Combine(artifacts, "windowfull-entered-window.png"));

    var nativeProcess = Process.GetProcessesByName("Windowfull.Native")
        .FirstOrDefault(process => !initialNativeIds.Contains(process.Id))
        ?? throw new InvalidOperationException("Chrome did not launch a Windowfull native host.");
    Require(
        WaitUntil(() => CountControlWindows(nativeProcess.Id) > 0, TimeSpan.FromSeconds(4)),
        "The native overlay did not become visible.");
    WaitUntil(() => DescribeVisibleWindows(nativeProcess.Id).Count >= 2, TimeSpan.FromSeconds(2));
    var visibleNativeWindows = DescribeVisibleWindows(nativeProcess.Id);
    Require(
        visibleNativeWindows.Count >= 2,
        $"The invisible resize ring did not become active. Native windows: {string.Join(", ", visibleNativeWindows)}");

    var initialVisibleBounds = GetVisibleBounds(handle);
    Require(
        WaitUntil(() => GetVisibleBounds(handle) == SystemInformation.WorkingArea, TimeSpan.FromSeconds(5)),
        "The overlay maximize control did not fill the monitor work area.");
    Require(
        WaitUntil(() => GetVisibleBounds(handle) == initialVisibleBounds, TimeSpan.FromSeconds(5)),
        "The overlay restore control did not return to the previous bounds.");

    Require(
        WaitUntil(() => CountControlWindows(nativeProcess.Id) == 0, TimeSpan.FromSeconds(6)),
        "Ctrl+Shift+H did not hide the overlay.");

    Require(
        WaitUntil(() => CountControlWindows(nativeProcess.Id) > 0, TimeSpan.FromSeconds(5)),
        "Ctrl+Shift+H did not restore the overlay.");

    var restored = WaitUntil(() =>
    {
        handle = FindChromeWindow(chromeProcess.Id);
        return handle != 0 && (Native.GetWindowLongPtr(handle, -16).ToInt64() & WsCaption) != 0;
    }, TimeSpan.FromSeconds(10));
    Require(restored, "Windowfull did not restore WS_CAPTION after the second Ctrl+Shift+F.");
    CaptureWindow(handle, Path.Combine(artifacts, "windowfull-restored-window.png"));

    Console.WriteLine("PASS Chrome popup caption removed");
    Console.WriteLine("PASS overlay visible and owned by native host");
    Console.WriteLine("PASS overlay maximize and restore controls");
    Console.WriteLine("PASS invisible edge resize ring active");
    Console.WriteLine("PASS controls hide and restore shortcut");
    Console.WriteLine("PASS tab returned to a captioned Chrome window");
    succeeded = true;
}
catch
{
    CaptureDesktop(Path.Combine(artifacts, "windowfull-failed.png"));
    Console.Error.WriteLine($"Isolated Chrome profile retained for diagnosis: {profile}");
    throw;
}
finally
{
    if (chromeProcess is not null)
    {
        StopChrome(chromeProcess);
    }

    if (Directory.Exists(profile) && succeeded)
    {
        Directory.Delete(profile, recursive: true);
    }
}

return 0;

static string FindRepoRoot()
{
    var current = new DirectoryInfo(AppContext.BaseDirectory);
    while (current is not null && !File.Exists(Path.Combine(current.FullName, "package.json")))
    {
        current = current.Parent;
    }

    return current?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
}

static string FindChrome()
{
    var overridePath = Environment.GetEnvironmentVariable("WINDOWFULL_CHROME_PATH");
    if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
    {
        return overridePath;
    }

    var candidates = new[]
    {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe")
    };

    return candidates.FirstOrDefault(File.Exists)
        ?? throw new FileNotFoundException("Google Chrome was not found.");
}

static Process StartChrome(string chrome, string extension, string profile, string url)
{
    var startInfo = new ProcessStartInfo
    {
        FileName = chrome,
        UseShellExecute = false
    };
    startInfo.ArgumentList.Add($"--user-data-dir={profile}");
    startInfo.ArgumentList.Add($"--load-extension={extension}");
    startInfo.ArgumentList.Add($"--disable-extensions-except={extension}");
    startInfo.ArgumentList.Add("--no-first-run");
    startInfo.ArgumentList.Add("--disable-default-apps");
    startInfo.ArgumentList.Add("--enable-logging");
    startInfo.ArgumentList.Add("--v=1");
    startInfo.ArgumentList.Add("--window-size=1000,700");
    startInfo.ArgumentList.Add("--window-position=120,100");
    startInfo.ArgumentList.Add(url);
    return Process.Start(startInfo) ?? throw new InvalidOperationException("Chrome did not start.");
}

static void StopChrome(Process process)
{
    process.Refresh();
    if (process.HasExited)
    {
        return;
    }

    process.CloseMainWindow();
    if (!process.WaitForExit(3000))
    {
        process.Kill(entireProcessTree: true);
        process.WaitForExit(3000);
    }
}

static nint WaitForChromeWindow(Process process, TimeSpan timeout)
{
    nint handle = 0;
    if (!WaitUntil(() => (handle = FindChromeWindow(process.Id)) != 0, timeout))
    {
        throw new TimeoutException("The isolated Chrome window did not appear.");
    }

    return handle;
}

static nint FindChromeWindow(int processId)
{
    var foreground = Native.GetForegroundWindow();
    var matches = new List<nint>();
    Native.EnumWindows((handle, _) =>
    {
        Native.GetWindowThreadProcessId(handle, out var ownerProcessId);
        if (ownerProcessId == processId && Native.IsWindowVisible(handle))
        {
            matches.Add(handle);
        }

        return true;
    }, 0);

    return matches.Contains(foreground) ? foreground : matches.FirstOrDefault();
}

static int CountControlWindows(int processId)
{
    var count = 0;
    Native.EnumWindows((handle, _) =>
    {
        Native.GetWindowThreadProcessId(handle, out var ownerProcessId);
        if (ownerProcessId == processId
            && Native.IsWindowVisible(handle)
            && Native.GetWindowRect(handle, out var bounds)
            && bounds.Right - bounds.Left <= 300
            && bounds.Bottom - bounds.Top <= 150)
        {
            count++;
        }

        return true;
    }, 0);
    return count;
}

static IReadOnlyList<string> DescribeVisibleWindows(int processId)
{
    var windows = new List<string>();
    Native.EnumWindows((handle, _) =>
    {
        Native.GetWindowThreadProcessId(handle, out var ownerProcessId);
        if (ownerProcessId == processId && Native.IsWindowVisible(handle))
        {
            if (Native.GetWindowRect(handle, out var bounds))
            {
                windows.Add($"0x{handle:X} {bounds.Right - bounds.Left}x{bounds.Bottom - bounds.Top}");
            }
            else
            {
                windows.Add($"0x{handle:X} unknown bounds");
            }
        }

        return true;
    }, 0);
    return windows;
}

static bool WaitUntil(Func<bool> condition, TimeSpan timeout)
{
    var stopwatch = Stopwatch.StartNew();
    while (stopwatch.Elapsed < timeout)
    {
        if (condition())
        {
            return true;
        }

        Thread.Sleep(100);
    }

    return false;
}

static void CaptureDesktop(string path)
{
    var bounds = SystemInformation.VirtualScreen;
    using var bitmap = new Bitmap(bounds.Width, bounds.Height);
    using var graphics = Graphics.FromImage(bitmap);
    graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size);
    bitmap.Save(path);
}

static void CaptureWindow(nint handle, string path)
{
    Require(Native.GetWindowRect(handle, out var bounds), "The Chrome window bounds could not be captured.");
    using var bitmap = new Bitmap(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
    using var graphics = Graphics.FromImage(bitmap);
    var deviceContext = graphics.GetHdc();
    try
    {
        Require(Native.PrintWindow(handle, deviceContext, 2), "Chrome did not render its diagnostic capture.");
    }
    finally
    {
        graphics.ReleaseHdc(deviceContext);
    }

    var region = GetRegionBounds(handle);
    if (region.Width > 0 && region.Height > 0)
    {
        using var visible = bitmap.Clone(
            new System.Drawing.Rectangle(region.Left, region.Top, region.Width, region.Height),
            bitmap.PixelFormat);
        visible.Save(path);
    }
    else
    {
        bitmap.Save(path);
    }
}

static System.Drawing.Rectangle GetWindowBounds(nint handle)
{
    Require(Native.GetWindowRect(handle, out var bounds), "The Chrome window bounds could not be read.");
    return System.Drawing.Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
}

static System.Drawing.Rectangle GetRegionBounds(nint handle)
{
    var region = Native.CreateRectRgn(0, 0, 1, 1);
    try
    {
        return Native.GetWindowRgn(handle, region) > 0 && Native.GetRgnBox(region, out var bounds) > 0
            ? System.Drawing.Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom)
            : System.Drawing.Rectangle.Empty;
    }
    finally
    {
        Native.DeleteObject(region);
    }
}

static System.Drawing.Rectangle GetVisibleBounds(nint handle)
{
    var window = GetWindowBounds(handle);
    var region = GetRegionBounds(handle);
    return region.IsEmpty
        ? window
        : new System.Drawing.Rectangle(
            window.Left + region.Left,
            window.Top + region.Top,
            region.Width,
            region.Height);
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    internal delegate bool EnumWindowsProc(nint handle, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumWindows(EnumWindowsProc callback, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(nint handle);

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(nint handle, out int processId);

    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(nint handle, out Rect bounds);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PrintWindow(nint handle, nint deviceContext, uint flags);

    [DllImport("user32.dll")]
    internal static extern int GetWindowRgn(nint handle, nint region);

    [DllImport("gdi32.dll")]
    internal static extern nint CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    internal static extern int GetRgnBox(nint region, out Rect bounds);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeleteObject(nint value);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    internal static extern nint GetWindowLongPtr(nint handle, int index);

}
