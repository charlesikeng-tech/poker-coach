using System.Runtime.InteropServices;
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
var sessionTracker = new SessionTracker();

// Restore stats from previous session.
var saved = store.LoadAll();
if (saved.Count > 0)
{
    tracker.RestoreStats(saved);
    Console.WriteLine($"  Restored stats for {saved.Count} players.");
}

var savedPositional = store.LoadAllPositional();
if (savedPositional.Count > 0)
{
    tracker.RestorePositionalStats(savedPositional);
    Console.WriteLine($"  Restored positional stats for {savedPositional.Count} players.");
}

// Persist completed sessions.
sessionTracker.SessionEnded += session =>
{
    try { store.SaveSession(session); }
    catch (Exception ex) { Console.Error.WriteLine($"[session] {ex.Message}"); }
};

// Live leak detection: compare hero session stats to reference ranges.
var leakEngine = new HudLeakEngine(sessionTracker);
leakEngine.LeakAlertRaised += alert =>
    Console.WriteLine($"  ⚠ Leak detected: {alert.Stat} {alert.Direction} ({alert.Rate:P1}) — range [{alert.RangeMin:P0}–{alert.RangeMax:P0}]");

using var server = new HudWebSocketServer(port, tracker, sessionTracker, leakEngine,
    loadSessions: () => store.LoadSessions());
server.Start();
Console.WriteLine("  WebSocket server started.");

// Wire watcher → tracker.
using var watcher = new HandHistoryWatcher(hhDirectory);
watcher.HandsParsed += (filePath, hands) =>
{
    tracker.ProcessHands(filePath, hands);
    Console.WriteLine($"  [{DateTimeOffset.UtcNow:HH:mm:ss}] {hands.Count} hand(s) from {Path.GetFileName(filePath)}");
};

// Restore file offsets from the previous session so existing files aren't re-parsed.
var savedOffsets = store.LoadFileOffsets();
if (savedOffsets.Count > 0)
{
    watcher.RestoreOffsets(savedOffsets);
    Console.WriteLine($"  Restored offsets for {savedOffsets.Count} files.");
}

// Catch up with existing files (stats only — no session/table creation).
// Session tracker is wired AFTER the scan so historical hands don't create a phantom session.
Console.WriteLine("  Scanning existing files...");
watcher.ScanExisting();
tracker.ClearTables();
Console.WriteLine($"  Ready. Watching for new hands. Press Ctrl+C to stop.");
Console.WriteLine();

// Wire session tracker to hero hand events (after scan to avoid phantom sessions).
tracker.HeroHandProcessed += (tableName, heroFacts, handTime) =>
    sessionTracker.RecordHeroHand(tableName, heroFacts, handTime);

// Periodic persistence (every 30 seconds) + session timeout check.
using var persistTimer = new Timer(_ =>
{
    try
    {
        var snapshots = tracker.GetAllSnapshots();
        if (snapshots.Count > 0) store.SaveAll(snapshots);
        var positionalSnapshots = tracker.GetAllPositionalSnapshots();
        if (positionalSnapshots.Count > 0) store.SaveAllPositional(positionalSnapshots);
        var offsets = watcher.GetOffsets();
        if (offsets.Count > 0) store.SaveFileOffsets(offsets);
        sessionTracker.CheckTimeout(DateTimeOffset.UtcNow);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"[persist] {ex.Message}");
    }
}, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

// Graceful shutdown.
var exitEvent = new ManualResetEventSlim(false);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    exitEvent.Set();
};

// Handle SIGTERM (parent process kill, OS shutdown, force-quit).
using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ => exitEvent.Set());

exitEvent.Wait();
Console.WriteLine("Shutting down...");

// End current session.
sessionTracker.Stop(DateTimeOffset.UtcNow);

// Final persistence — file offsets FIRST (critical to prevent re-processing on restart;
// stats are also saved periodically so losing the final save is less impactful).
var finalOffsets = watcher.GetOffsets();
if (finalOffsets.Count > 0) store.SaveFileOffsets(finalOffsets);
var finalSnapshots = tracker.GetAllSnapshots();
if (finalSnapshots.Count > 0) store.SaveAll(finalSnapshots);
var finalPositional = tracker.GetAllPositionalSnapshots();
if (finalPositional.Count > 0) store.SaveAllPositional(finalPositional);
Console.WriteLine($"Saved stats for {finalSnapshots.Count} players, {finalOffsets.Count} file offsets. Goodbye.");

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
