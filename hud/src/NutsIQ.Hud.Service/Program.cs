using NutsIQ.Hud.Service.Server;
using NutsIQ.Hud.Service.Stats;
using NutsIQ.Hud.Service.Tables;
using NutsIQ.Hud.Service.Watcher;

// --- Configuration ---
var hhDirectory = args.Length > 0 ? args[0] : DefaultHandHistoryDirectory();
var port = 9876;
var dbPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "NutsIQ",
    "hud-stats.db");

Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

Console.WriteLine($"NutsIQ HUD Service");
Console.WriteLine($"  Hand history dir : {hhDirectory}");
Console.WriteLine($"  WebSocket        : ws://localhost:{port}/");
Console.WriteLine($"  Database         : {dbPath}");
Console.WriteLine();

// --- Bootstrap ---
using var store = new StatsStore(dbPath);
var tracker = new TableTracker();

// Restore stats from previous session.
var saved = store.LoadAll();
if (saved.Count > 0)
{
    tracker.RestoreStats(saved);
    Console.WriteLine($"  Restored stats for {saved.Count} players.");
}

using var server = new HudWebSocketServer(port, tracker);
server.Start();
Console.WriteLine("  WebSocket server started.");

// Periodic persistence (every 30 seconds).
using var persistTimer = new Timer(_ =>
{
    try
    {
        var snapshots = tracker.GetAllSnapshots();
        if (snapshots.Count > 0) store.SaveAll(snapshots);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"[persist] {ex.Message}");
    }
}, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

// Wire watcher → tracker.
using var watcher = new HandHistoryWatcher(hhDirectory);
watcher.HandsParsed += (filePath, hands) =>
{
    tracker.ProcessHands(filePath, hands);
    Console.WriteLine($"  [{DateTimeOffset.UtcNow:HH:mm:ss}] {hands.Count} hand(s) from {Path.GetFileName(filePath)}");
};

// Catch up with existing files.
Console.WriteLine("  Scanning existing files...");
watcher.ScanExisting();
Console.WriteLine($"  Ready. Watching for new hands. Press Ctrl+C to stop.");
Console.WriteLine();

// Graceful shutdown.
var exitEvent = new ManualResetEventSlim(false);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    exitEvent.Set();
};

exitEvent.Wait();
Console.WriteLine("Shutting down...");

// Final persistence.
var finalSnapshots = tracker.GetAllSnapshots();
if (finalSnapshots.Count > 0) store.SaveAll(finalSnapshots);
Console.WriteLine($"Saved stats for {finalSnapshots.Count} players. Goodbye.");

static string DefaultHandHistoryDirectory()
{
    // Winamax stores hand histories under:
    //   macOS: ~/Library/Application Support/winamax/documents/accounts/{pseudo}/history/
    //   Windows: %LOCALAPPDATA%\winamax\documents\accounts\{pseudo}\history\
    // We search for the first account directory that contains a history folder.

    string winamaxBase;
    if (OperatingSystem.IsMacOS())
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        winamaxBase = Path.Combine(home, "Library", "Application Support", "winamax", "documents", "accounts");
    }
    else if (OperatingSystem.IsWindows())
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        winamaxBase = Path.Combine(appData, "winamax", "documents", "accounts");
    }
    else
    {
        return Path.Combine(Directory.GetCurrentDirectory(), "hand-histories");
    }

    if (Directory.Exists(winamaxBase))
    {
        foreach (var accountDir in Directory.EnumerateDirectories(winamaxBase))
        {
            var historyDir = Path.Combine(accountDir, "history");
            if (Directory.Exists(historyDir))
            {
                return historyDir;
            }
        }
    }

    // Fallback: current directory.
    return Path.Combine(Directory.GetCurrentDirectory(), "hand-histories");
}
