using NutsIQ.Hud.Service.Stats;

namespace NutsIQ.Hud.Service.Tables;

/// <summary>
/// Represents one poker table currently being watched, with the players seated and their stats.
/// </summary>
public sealed class ActiveTable
{
    public string TableName { get; }

    /// <summary>Source file path that feeds this table.</summary>
    public string FilePath { get; }

    /// <summary>Ordered list of current seat occupants (player name → seat number).</summary>
    public IReadOnlyDictionary<string, int> Seats => _seats;

    /// <summary>Last time a hand was processed for this table.</summary>
    public DateTimeOffset LastHandAt { get; private set; }

    private readonly Dictionary<string, int> _seats = new(StringComparer.Ordinal);

    public ActiveTable(string tableName, string filePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(tableName);
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        TableName = tableName;
        FilePath = filePath;
    }

    /// <summary>Updates the seat map from the latest hand and records the timestamp.</summary>
    public void UpdateSeats(IReadOnlyList<(string PlayerName, int SeatNumber)> seats, DateTimeOffset handTime)
    {
        _seats.Clear();
        foreach (var (name, seat) in seats)
        {
            _seats[name] = seat;
        }

        LastHandAt = handTime;
    }
}
