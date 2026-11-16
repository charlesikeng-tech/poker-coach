using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Identity;
using PokerCoach.Domain.Subscriptions;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Billing;

internal sealed class AdminAuditEntryConfiguration : IEntityTypeConfiguration<AdminAuditEntry>
{
    public void Configure(EntityTypeBuilder<AdminAuditEntry> builder)
    {
        builder.ToTable("admin_audit_log", "subscriptions");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Action).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.Payload).HasMaxLength(AdminAuditEntry.PayloadMaxLength);

        // The admin who acted: the log row stays when the admin account is deleted (no FK on AdminUserId).
        builder.HasIndex(e => e.Timestamp);
        builder.HasIndex(e => e.Action);
    }
}

internal sealed class AuditLogStore(PokerCoachDbContext db) : IAuditLogStore
{
    public async Task AppendAsync(AdminAuditEntry entry, CancellationToken cancellationToken)
    {
        db.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AuditLogPage> ListAsync(
        int page,
        int pageSize,
        AdminAction? action,
        CancellationToken cancellationToken)
    {
        var query = db.Set<AdminAuditEntry>().AsNoTracking().AsQueryable();

        if (action is { } a)
        {
            query = query.Where(e => e.Action == a);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        // Left-join with users to resolve admin and target emails; both may be absent (deleted accounts).
        var items = await (from e in query
                           join admin in db.Set<User>() on e.AdminUserId equals admin.Id into admins
                           from admin in admins.DefaultIfEmpty()
                           join target in db.Set<User>() on e.TargetUserId equals target.Id into targets
                           from target in targets.DefaultIfEmpty()
                           orderby e.Timestamp descending
                           select new AuditLogEntry(
                               e.Id,
                               e.AdminUserId,
                               admin != null ? admin.Email : null,
                               e.Action,
                               e.TargetUserId,
                               target != null ? target.Email : null,
                               e.Payload,
                               e.Timestamp))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new AuditLogPage(items, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyList<AuditLogEntry>> ListAllAsync(AdminAction? action, CancellationToken cancellationToken)
    {
        var query = db.Set<AdminAuditEntry>().AsNoTracking().AsQueryable();

        if (action is { } a)
        {
            query = query.Where(e => e.Action == a);
        }

        return await (from e in query
                      join admin in db.Set<User>() on e.AdminUserId equals admin.Id into admins
                      from admin in admins.DefaultIfEmpty()
                      join target in db.Set<User>() on e.TargetUserId equals target.Id into targets
                      from target in targets.DefaultIfEmpty()
                      orderby e.Timestamp descending
                      select new AuditLogEntry(
                          e.Id,
                          e.AdminUserId,
                          admin != null ? admin.Email : null,
                          e.Action,
                          e.TargetUserId,
                          target != null ? target.Email : null,
                          e.Payload,
                          e.Timestamp))
            .Take(50_000)
            .ToListAsync(cancellationToken);
    }
}
