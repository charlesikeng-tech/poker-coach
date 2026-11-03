namespace NutsIQ.Hud.Service.Watcher;

/// <summary>
/// Tracks how far a file has been read. When the file shrinks (replaced by the room client),
/// the offset resets to zero so the file is re-parsed from the start.
/// </summary>
public sealed class FileReadState
{
    public string FilePath { get; }

    /// <summary>Byte offset of the next unread position.</summary>
    public long Offset { get; private set; }

    public FileReadState(string filePath, long offset = 0)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        FilePath = filePath;
        Offset = offset;
    }

    /// <summary>
    /// Reads new content appended since the last read. Returns the new text, or null if nothing
    /// new. Resets and re-reads from the start when the file is shorter than the last offset.
    /// </summary>
    public string? ReadIncremental()
    {
        if (!File.Exists(FilePath)) return null;

        using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var length = stream.Length;

        if (length < Offset)
        {
            // File was replaced (shorter): re-read from the start.
            Offset = 0;
        }

        if (length == Offset) return null;

        stream.Seek(Offset, SeekOrigin.Begin);
        using var reader = new StreamReader(stream, leaveOpen: true);
        var content = reader.ReadToEnd();
        Offset = stream.Position;
        return content.Length > 0 ? content : null;
    }
}
