using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Subscriptions;

public sealed record AuditLogEntry(Guid Id, Guid AdminUserId, string? AdminEmail, AdminAction Action, Guid? TargetUserId, string? TargetEmail, string? Payload, DateTimeOffset Timestamp);

public sealed record AuditLogPage(IReadOnlyList<AuditLogEntry> Items, int Page, int PageSize, int TotalCount);

public interface IAuditLogStore
{
    Task AppendAsync(AdminAuditEntry entry, CancellationToken cancellationToken);

    Task<AuditLogPage> ListAsync(int page, int pageSize, AdminAction? action, CancellationToken cancellationToken);

    /// <summary>All entries ordered by most recent first, with optional action filter, capped at 50 000 rows, for CSV export.</summary>
    Task<IReadOnlyList<AuditLogEntry>> ListAllAsync(AdminAction? action, CancellationToken cancellationToken);
}
