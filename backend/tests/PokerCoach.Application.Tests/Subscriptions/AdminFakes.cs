using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Application.Tests.Subscriptions;

/// <summary>A no-op admin user store for tests that don't exercise user management.</summary>
internal sealed class NullAdminUserStore : IAdminUserStore
{
    public Task<AdminUserPage> SearchUsersAsync(string? query, Plan? plan, bool? banned, int page, int pageSize, CancellationToken cancellationToken) =>
        Task.FromResult(new AdminUserPage([], page, pageSize, 0));

    public Task<AdminUserSummary?> FindUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<AdminUserSummary?>(null);

    public Task<IReadOnlyList<AdminUserSummary>> ListAllUsersAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AdminUserSummary>>([]);
}

/// <summary>A no-op credit adjustment store for tests that don't exercise credit management.</summary>
internal sealed class NullCreditAdjustmentStore : ICreditAdjustmentStore
{
    public Task SaveAsync(CreditAdjustment adjustment, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<CreditAdjustmentView>> ListByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CreditAdjustmentView>>([]);

    public Task<int> BalanceAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(0);

    public Task<IReadOnlyList<CreditAdjustmentExportView>> ListAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CreditAdjustmentExportView>>([]);
}

/// <summary>A no-op audit log store for tests that don't exercise the audit log.</summary>
internal sealed class NullAuditLogStore : IAuditLogStore
{
    public readonly List<AdminAuditEntry> Entries = [];

    public Task AppendAsync(AdminAuditEntry entry, CancellationToken cancellationToken)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<AuditLogPage> ListAsync(int page, int pageSize, AdminAction? action, CancellationToken cancellationToken) =>
        Task.FromResult(new AuditLogPage([], page, pageSize, 0));

    public Task<IReadOnlyList<AuditLogEntry>> ListAllAsync(AdminAction? action, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AuditLogEntry>>([]);
}
