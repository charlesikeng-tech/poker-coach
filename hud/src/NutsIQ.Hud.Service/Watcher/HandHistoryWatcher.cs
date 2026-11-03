using PokerCoach.HandHistories;
using PokerCoach.HandHistories.Winamax;

namespace NutsIQ.Hud.Service.Watcher;

/// <summary>
/// Watches a directory for Winamax hand-history files and raises <see cref="HandsParsed"/> for
/// every new batch of hands detected. Uses <see cref="FileSystemWatcher"/> for instant
/// notification, backed by a periodic poll as a safety net (FSW can miss events on some OS/FS
/// combinations).
/// </summary>
public sealed class HandHistoryWatcher : IDisposable
{
    private readonly string _directory;
    private readonly IHandHistoryParser _parser = new WinamaxHandHistoryParser();
    private readonly Dictionary<string, FileReadState> _fileStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly FileSystemWatcher? _fsWatcher;
    private readonly Timer? _pollTimer;
    private readonly object _lock = new();
    private bool _disposed;

    /// <summary>Raised on the watcher's internal thread when new hands are parsed from a file.</summary>
    public event Action<string, IReadOnlyList<ParsedHand>>? HandsParsed;

    /// <param name="directory">The directory to watch (e.g. ~/Documents/Winamax Poker/HandHistory/).</param>
    /// <param name="pollIntervalMs">Fallback poll interval in milliseconds. Default 5 000 ms.</param>
    public HandHistoryWatcher(string directory, int pollIntervalMs = 5_000)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        _directory = directory;

        if (!Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // FileSystemWatcher for real-time notifications.
        _fsWatcher = new FileSystemWatcher(directory, "*.txt")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            IncludeSubdirectories = true,
            EnableRaisingEvents = true,
        };
        _fsWatcher.Changed += OnFileChanged;
        _fsWatcher.Created += OnFileChanged;

        // Safety-net poll: FSW can miss events on network drives or under heavy load.
        _pollTimer = new Timer(_ => PollAll(), null, pollIntervalMs, pollIntervalMs);
    }

    /// <summary>
    /// Restores file read offsets from a previous session so existing files aren't re-read.
    /// Must be called before <see cref="ScanExisting"/>.
    /// </summary>
    public void RestoreOffsets(IReadOnlyDictionary<string, long> offsets)
    {
        lock (_lock)
        {
            foreach (var (filePath, offset) in offsets)
            {
                _fileStates[filePath] = new FileReadState(filePath, offset);
            }
        }
    }

    /// <summary>Returns current file read offsets for persistence.</summary>
    public IReadOnlyDictionary<string, long> GetOffsets()
    {
        lock (_lock)
        {
            return _fileStates.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value.Offset,
                StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>Scans all existing files once (e.g. on startup to catch up).</summary>
    public void ScanExisting()
    {
        foreach (var file in Directory.EnumerateFiles(_directory, "*.txt", SearchOption.AllDirectories))
        {
            ProcessFile(file);
        }
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e) => ProcessFile(e.FullPath);

    /// <summary>
    /// Winamax hand headers always start with this prefix (both tournament and cash game).
    /// Used to skip partial hand content at the start of an incremental read.
    /// </summary>
    private const string HandHeaderMarker = "Winamax Poker - ";

    private void ProcessFile(string filePath)
    {
        if (_disposed) return;

        lock (_lock)
        {
            if (!_fileStates.TryGetValue(filePath, out var state))
            {
                state = new FileReadState(filePath);
                _fileStates[filePath] = state;
            }

            var content = state.ReadIncremental();
            if (content is null) return;

            // When reading incrementally, the content may start with the tail of a partial hand
            // (Winamax was still writing when the previous read ran). The parser rejects all content
            // if the first non-empty line isn't a hand header, so we skip to the first header.
            content = SkipToFirstHeader(content);
            if (content is null) return;

            var result = _parser.Parse(content);
            if (result.Hands.Count > 0)
            {
                HandsParsed?.Invoke(filePath, result.Hands);
            }
        }
    }

    /// <summary>
    /// Returns the content starting from the first Winamax hand header line, or null if none found.
    /// This safely skips any partial hand residue from the previous incremental read.
    /// </summary>
    private static string? SkipToFirstHeader(string content)
    {
        // Fast path: content already starts with a header.
        var trimmed = content.AsSpan().TrimStart('\n').TrimStart('\r');
        if (trimmed.StartsWith(HandHeaderMarker))
            return content;

        // Find the first line that starts a hand.
        var index = content.IndexOf('\n' + HandHeaderMarker, StringComparison.Ordinal);
        if (index < 0) return null;

        return content[(index + 1)..]; // +1 to skip the \n before the header.
    }

    private void PollAll()
    {
        if (_disposed) return;

        try
        {
            foreach (var file in Directory.EnumerateFiles(_directory, "*.txt", SearchOption.AllDirectories))
            {
                ProcessFile(file);
            }
        }
        catch (DirectoryNotFoundException)
        {
            // Directory may have been deleted while polling.
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _fsWatcher?.Dispose();
        _pollTimer?.Dispose();
    }
}
