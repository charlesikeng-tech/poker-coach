using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using PokerCoach.Api.Authentication;
using PokerCoach.Api.Errors;
using PokerCoach.Application.Coaching;
using PokerCoach.Application.Identity;
using PokerCoach.Application.Subscriptions;
using PokerCoach.Domain.Subscriptions;

namespace PokerCoach.Api.Admin;

/// <param name="Plan">Pro or Elite; Pro when omitted.</param>
/// <param name="EndsAt">Null: until revoked.</param>
public sealed record GrantRequest(string? Email, Plan? Plan, string? Reason, DateTimeOffset? EndsAt);

public sealed record GrantResponse(Guid UserId, string DisplayName, string? Email, Plan Plan, string Reason, DateTimeOffset? EndsAt, DateTimeOffset GrantedAt);

/// <param name="StripeUrl">The customer in the Stripe dashboard, where refunds and cancellations are done.</param>
public sealed record SubscriberResponse(
    Guid UserId,
    string DisplayName,
    string? Email,
    SubscriptionStatus? Status,
    Plan? Tier,
    BillingInterval? Interval,
    DateTimeOffset? CurrentPeriodEnd,
    bool CancelAtPeriodEnd,
    Uri StripeUrl);

public sealed record AiTaskUsageResponse(AiTask Task, int Billed, int Failed, int UnknownCost, int Credits, decimal CostUsd, decimal? CostPerCreditUsd);

public sealed record AiUserUsageResponse(Guid? UserId, string? Email, int Credits, decimal CostUsd);

/// <param name="SpendUsd">Settled calls at their real cost plus the ceilings still reserved (ADR-0017).</param>
public sealed record AiUsageResponse(
    DateTimeOffset MonthStart,
    decimal BudgetUsd,
    decimal SpendUsd,
    decimal OpenReservationsUsd,
    IReadOnlyList<AiTaskUsageResponse> Tasks,
    IReadOnlyList<AiUserUsageResponse> TopUsers);

public sealed record InvitationRequest(string? Email, Plan? Plan, string? Reason, DateTimeOffset? GrantEndsAt);

public sealed record InvitationResponse(
    Guid Id,
    string Email,
    Plan Plan,
    string Reason,
    DateTimeOffset? GrantEndsAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? AcceptedAt,
    DateTimeOffset CreatedAt);

public sealed record AdminOverviewResponse(IReadOnlyList<GrantResponse> Grants, IReadOnlyList<SubscriberResponse> Subscribers, IReadOnlyList<InvitationResponse> Invitations);

// ── User management DTOs ──

public sealed record AdminUserSummaryResponse(
    Guid UserId,
    string DisplayName,
    string? Email,
    string Plan,
    string PlanSource,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastLoginAt,
    bool IsBanned);

public sealed record AdminUserPageResponse(IReadOnlyList<AdminUserSummaryResponse> Items, int Page, int PageSize, int TotalCount);

public sealed record AdminUserDetailResponse(
    Guid UserId,
    string DisplayName,
    string? Email,
    string Plan,
    string PlanSource,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastLoginAt,
    bool IsBanned,
    int CreditsUsedThisMonth,
    int MonthlyCredits,
    int PurchasedCreditsBalance,
    int ManualCreditsBalance,
    GrantResponse? Grant,
    SubscriberResponse? Subscription,
    IReadOnlyList<CreditAdjustmentResponse> CreditAdjustments);

public sealed record CreditAdjustmentRequest(int? Amount, string? Reason);

public sealed record CreditAdjustmentResponse(Guid Id, int Amount, string Reason, Guid AdjustedBy, DateTimeOffset AdjustedAt);

// ── Audit log DTOs ──

public sealed record AuditLogEntryResponse(
    Guid Id,
    Guid AdminUserId,
    string? AdminEmail,
    string Action,
    Guid? TargetUserId,
    string? TargetEmail,
    string? Payload,
    DateTimeOffset Timestamp);

public sealed record AuditLogPageResponse(IReadOnlyList<AuditLogEntryResponse> Items, int Page, int PageSize, int TotalCount);

public sealed record DashboardStatsResponse(
    int Dau, int Wau, int Mau, int TotalUsers,
    int SignupsLast30Days, int ChurnedLast30Days,
    decimal AiSpendThisMonthUsd, int CreditsConsumedThisMonth,
    int ActiveSubscriptions,
    Dictionary<string, int> SubscribersByPlan,
    DateTimeOffset GeneratedAt);

// ── Feature flag DTOs ──

public sealed record FlagRequest(string? Description, bool? Enabled);

// ── Broadcast banner DTOs ──

public sealed record BannerRequest(
    string? Title,
    string? Message,
    string? Variant,
    string? TargetPlan,
    bool? IsDismissable,
    DateTimeOffset? StartsAt,
    DateTimeOffset? ExpiresAt,
    bool? IsActive);

public sealed record BannerResponse(
    Guid Id,
    string Title,
    string Message,
    string Variant,
    string? TargetPlan,
    bool IsDismissable,
    DateTimeOffset StartsAt,
    DateTimeOffset? ExpiresAt,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
public sealed record FlagOverrideRequest(bool? Enabled);
public sealed record FlagResponse(string Name, bool EnabledGlobally, string Description, DateTimeOffset UpdatedAt, int OverrideCount);
public sealed record FlagOverrideResponse(string FlagName, Guid UserId, string? UserEmail, bool Enabled, DateTimeOffset SetAt);

public sealed record PromptBlockResponse(string Name, string Category, string Text);
public sealed record PromptPreviewRequest(string? TaskName, string? StakesLevel, string? Format);
public sealed record PromptPreviewResponse(string TaskName, string AssembledInstructions);

/// <summary>
/// Administration (ADR-0015): offered Pro access and the list of subscribers. Every route checks that the
/// signed-in account is an administrator (configured emails); others get 403 ADMIN_REQUIRED.
/// </summary>
public static class AdminEndpoints
{
    private const int TopAiUsers = 10;

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/admin").WithTags("Admin").AddEndpointFilter<AdminOnlyFilter>();
        group.MapGet("", GetAsync);
        group.MapGet("/ai-usage", GetAiUsageAsync);
        group.MapPut("/grants", GrantAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapDelete("/grants/{userId:guid}", RevokeAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapPost("/invitations", InviteAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapDelete("/invitations/{id:guid}", DeleteInvitationAsync).AddEndpointFilter<AntiforgeryValidationFilter>();

        // User management
        group.MapGet("/users", SearchUsersAsync);
        group.MapGet("/users/export", ExportUsersAsync);
        group.MapGet("/users/{userId:guid}", GetUserDetailAsync);
        group.MapPost("/users/{userId:guid}/credits", AdjustCreditsAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapPut("/users/{userId:guid}/ban", BanUserAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapDelete("/users/{userId:guid}/ban", UnbanUserAsync).AddEndpointFilter<AntiforgeryValidationFilter>();

        // Audit log
        group.MapGet("/audit-log", GetAuditLogAsync);
        group.MapGet("/audit-log/export", ExportAuditLogAsync);

        // Credit adjustments export
        group.MapGet("/credits/export", ExportCreditsAsync);

        // Dashboard stats
        group.MapGet("/stats", GetStatsAsync);

        // Feature flags
        group.MapGet("/flags", ListFlagsAsync);
        group.MapPut("/flags/{name}", UpsertFlagAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapDelete("/flags/{name}", DeleteFlagAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapGet("/flags/{name}/overrides", ListFlagOverridesAsync);
        group.MapPut("/flags/{name}/overrides/{userId:guid}", SetFlagOverrideAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapDelete("/flags/{name}/overrides/{userId:guid}", RemoveFlagOverrideAsync).AddEndpointFilter<AntiforgeryValidationFilter>();

        // Impersonation
        group.MapPost("/impersonate/{userId:guid}", StartImpersonationAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapPost("/impersonate/stop", StopImpersonationAsync).AddEndpointFilter<AntiforgeryValidationFilter>();

        // Broadcast banners
        group.MapGet("/banners", ListBannersAsync);
        group.MapPost("/banners", CreateBannerAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapPut("/banners/{id:guid}", UpdateBannerAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapDelete("/banners/{id:guid}", DeleteBannerAsync).AddEndpointFilter<AntiforgeryValidationFilter>();

        // AI prompts (read-only viewer)
        group.MapGet("/prompts", ListPromptsAsync);
        group.MapPost("/prompts/preview", PreviewPromptAsync).AddEndpointFilter<AntiforgeryValidationFilter>();

        return endpoints;
    }

    private static async Task<Ok<AdminOverviewResponse>> GetAsync(AdminService admin, InvitationService invitationService, CancellationToken cancellationToken)
    {
        var grants = await admin.ListGrantsAsync(cancellationToken);
        var subscribers = await admin.ListSubscribersAsync(cancellationToken);
        var invitations = await invitationService.ListAsync(cancellationToken);
        return TypedResults.Ok(new AdminOverviewResponse(
            [.. grants.Select(g => new GrantResponse(g.UserId, g.DisplayName, g.Email, g.Plan, g.Reason, g.EndsAt, g.GrantedAt))],
            [.. subscribers.Select(s => new SubscriberResponse(
                s.UserId,
                s.DisplayName,
                s.Email,
                s.Status,
                s.Tier,
                s.Interval,
                s.CurrentPeriodEnd,
                s.CancelAtPeriodEnd,
                new Uri($"https://dashboard.stripe.com/customers/{Uri.EscapeDataString(s.CustomerId)}")))],
            [.. invitations.Select(i => new InvitationResponse(i.Id, i.Email, i.Plan, i.Reason, i.GrantEndsAt, i.ExpiresAt, i.AcceptedAt, i.CreatedAt))]));
    }

    /// <summary>The month's AI spend against the budget, cost per credit by task, the heaviest users.</summary>
    private static async Task<Ok<AiUsageResponse>> GetAiUsageAsync(AiUsageGuard guard, CancellationToken cancellationToken)
    {
        var overview = await guard.MonthOverviewAsync(TopAiUsers, cancellationToken);
        var report = overview.Report;
        return TypedResults.Ok(new AiUsageResponse(
            overview.MonthStart,
            overview.BudgetUsd,
            report.SpendUsd,
            report.OpenReservationsUsd,
            [.. report.Tasks.Select(t => new AiTaskUsageResponse(t.Task, t.Billed, t.Failed, t.UnknownCost, t.Credits, t.CostUsd, t.CostPerCreditUsd))],
            [.. report.TopUsers.Select(u => new AiUserUsageResponse(u.UserId, u.Email, u.Credits, u.CostUsd))]));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> GrantAsync(
        GrantRequest request,
        HttpContext context,
        AdminService admin,
        CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        var result = await admin.GrantAsync(adminId, request.Email ?? string.Empty, request.Plan ?? Plan.Pro, request.Reason ?? string.Empty, request.EndsAt, cancellationToken);
        return result switch
        {
            GrantResult.Granted => TypedResults.NoContent(),
            GrantResult.UserNotFound => ApiProblems.WithCode(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "No account uses this email."),
            GrantResult.EndInPast => ApiProblems.Validation("endsAt", "Must be in the future."),
            GrantResult.InvalidPlan => ApiProblems.Validation("plan", "Must be pro or elite."),
            _ => ApiProblems.Validation("reason", "Required."),
        };
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RevokeAsync(Guid userId, HttpContext context, AdminService admin, CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        return await admin.RevokeAsync(adminId, userId, cancellationToken)
            ? TypedResults.NoContent()
            : ApiProblems.WithCode(StatusCodes.Status404NotFound, "GRANT_NOT_FOUND", "This account has no offered access.");
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> InviteAsync(
        InvitationRequest request,
        HttpContext context,
        InvitationService invitationService,
        IOptions<AppOptions> app,
        IHostEnvironment environment,
        CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        var signUpUrl = new Uri(app.Value.BaseUrl(context, environment), "/sign-in").ToString();
        var result = await invitationService.InviteAsync(
            adminId,
            request.Email ?? string.Empty,
            request.Plan ?? Plan.Pro,
            request.Reason ?? string.Empty,
            request.GrantEndsAt,
            expiresIn: null,
            signUpUrl,
            cancellationToken);
        return result switch
        {
            InvitationResult.Sent => TypedResults.NoContent(),
            InvitationResult.AlreadyRegistered => ApiProblems.WithCode(StatusCodes.Status409Conflict, "ALREADY_REGISTERED", "This email already has an account. Use Grant instead."),
            InvitationResult.InvalidEmail => ApiProblems.Validation("email", "Invalid email address."),
            InvitationResult.InvalidPlan => ApiProblems.Validation("plan", "Must be pro, elite or ultimate."),
            InvitationResult.EndInPast => ApiProblems.Validation("grantEndsAt", "Must be in the future."),
            _ => ApiProblems.Validation("reason", "Required."),
        };
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteInvitationAsync(Guid id, InvitationService invitationService, CancellationToken cancellationToken) =>
        await invitationService.DeleteAsync(id, cancellationToken)
            ? TypedResults.NoContent()
            : ApiProblems.WithCode(StatusCodes.Status404NotFound, "INVITATION_NOT_FOUND", "This invitation does not exist.");

    // ── User management ───────────────────────────────────────────────────

    private static async Task<Ok<AdminUserPageResponse>> SearchUsersAsync(
        string? search,
        string? plan,
        string? banned,
        int? page,
        int? pageSize,
        AdminService admin,
        CancellationToken cancellationToken)
    {
        var planFilter = Enum.TryParse<Plan>(plan, ignoreCase: true, out var p) ? p : (Plan?)null;
        var bannedFilter = bool.TryParse(banned, out var b) ? b : (bool?)null;
        var result = await admin.SearchUsersAsync(search, planFilter, bannedFilter, page ?? 1, Math.Clamp(pageSize ?? 20, 1, 100), cancellationToken);
        return TypedResults.Ok(new AdminUserPageResponse(
            [.. result.Items.Select(u => new AdminUserSummaryResponse(
                u.UserId, u.DisplayName, u.Email,
                u.Plan.ToString().ToLowerInvariant(),
                ToCamelCase(u.PlanSource.ToString()),
                u.CreatedAt, u.LastLoginAt, u.IsBanned))],
            result.Page,
            result.PageSize,
            result.TotalCount));
    }

    private static async Task<Results<Ok<AdminUserDetailResponse>, ProblemHttpResult>> GetUserDetailAsync(
        Guid userId,
        AdminService admin,
        CancellationToken cancellationToken)
    {
        var detail = await admin.GetUserDetailAsync(userId, cancellationToken);
        if (detail is null)
        {
            return ApiProblems.WithCode(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "This account does not exist.");
        }

        var adjustments = await admin.ListCreditAdjustmentsAsync(userId, cancellationToken);
        SubscriberResponse? subResponse = detail.Subscription is { } sub
            ? new SubscriberResponse(
                sub.UserId, sub.DisplayName, sub.Email, sub.Status, sub.Tier, sub.Interval, sub.CurrentPeriodEnd, sub.CancelAtPeriodEnd,
                new Uri($"https://dashboard.stripe.com/customers/{Uri.EscapeDataString(sub.CustomerId)}"))
            : null;
        GrantResponse? grantResponse = detail.Grant is { } g
            ? new GrantResponse(g.UserId, g.DisplayName, g.Email, g.Plan, g.Reason, g.EndsAt, g.GrantedAt)
            : null;

        return TypedResults.Ok(new AdminUserDetailResponse(
            detail.UserId, detail.DisplayName, detail.Email,
            detail.Plan.ToString().ToLowerInvariant(),
            ToCamelCase(detail.PlanSource.ToString()),
            detail.CreatedAt, detail.LastLoginAt, detail.IsBanned,
            detail.CreditsUsedThisMonth, detail.MonthlyCredits,
            detail.PurchasedCreditsBalance, detail.ManualCreditsBalance,
            grantResponse, subResponse,
            [.. adjustments.Select(a => new CreditAdjustmentResponse(a.Id, a.Amount, a.Reason, a.AdjustedBy, a.AdjustedAt))]));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> AdjustCreditsAsync(
        Guid userId,
        CreditAdjustmentRequest request,
        HttpContext context,
        AdminService admin,
        CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        var result = await admin.AdjustCreditsAsync(adminId, userId, request.Amount ?? 0, request.Reason ?? string.Empty, cancellationToken);
        return result switch
        {
            CreditAdjustmentResult.Adjusted => TypedResults.NoContent(),
            CreditAdjustmentResult.UserNotFound => ApiProblems.WithCode(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "This account does not exist."),
            CreditAdjustmentResult.InvalidAmount => ApiProblems.WithCode(StatusCodes.Status400BadRequest, "INVALID_AMOUNT", "Amount must not be zero."),
            CreditAdjustmentResult.WouldGoNegative => ApiProblems.WithCode(StatusCodes.Status400BadRequest, "WOULD_GO_NEGATIVE", "This adjustment would bring the manual credit balance below zero."),
            _ => ApiProblems.Validation("reason", "Required."),
        };
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> BanUserAsync(
        Guid userId,
        HttpContext context,
        AdminService admin,
        CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        var result = await admin.BanUserAsync(adminId, userId, cancellationToken);
        return result switch
        {
            BanResult.Banned => TypedResults.NoContent(),
            BanResult.UserNotFound => ApiProblems.WithCode(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "This account does not exist."),
            _ => ApiProblems.WithCode(StatusCodes.Status409Conflict, "ALREADY_BANNED", "This account is already banned."),
        };
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UnbanUserAsync(
        Guid userId,
        HttpContext context,
        AdminService admin,
        CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        var result = await admin.UnbanUserAsync(adminId, userId, cancellationToken);
        return result switch
        {
            UnbanResult.Unbanned => TypedResults.NoContent(),
            UnbanResult.UserNotFound => ApiProblems.WithCode(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "This account does not exist."),
            _ => ApiProblems.WithCode(StatusCodes.Status409Conflict, "NOT_BANNED", "This account is not banned."),
        };
    }

    // ── Audit log ────────────────────────────────────────────────────────

    private static async Task<Ok<AuditLogPageResponse>> GetAuditLogAsync(
        int? page,
        int? pageSize,
        string? action,
        AdminService admin,
        CancellationToken cancellationToken)
    {
        var actionFilter = Enum.TryParse<AdminAction>(action, ignoreCase: true, out var a) ? a : (AdminAction?)null;
        var result = await admin.ListAuditLogAsync(page ?? 1, Math.Clamp(pageSize ?? 20, 1, 100), actionFilter, cancellationToken);
        return TypedResults.Ok(new AuditLogPageResponse(
            [.. result.Items.Select(e => new AuditLogEntryResponse(
                e.Id, e.AdminUserId, e.AdminEmail,
                ToCamelCase(e.Action.ToString()),
                e.TargetUserId, e.TargetEmail,
                e.Payload, e.Timestamp))],
            result.Page,
            result.PageSize,
            result.TotalCount));
    }

    // ── CSV exports ──────────────────────────────────────────────────────

    private static async Task<IResult> ExportUsersAsync(
        IAdminUserStore userStore,
        CancellationToken cancellationToken)
    {
        var users = await userStore.ListAllUsersAsync(cancellationToken);
        var rows = users.Select(u => new string[]
        {
            u.UserId.ToString(),
            u.DisplayName,
            u.Email ?? string.Empty,
            u.Plan.ToString().ToLowerInvariant(),
            ToCamelCase(u.PlanSource.ToString()),
            u.CreatedAt.ToString("O"),
            u.LastLoginAt.ToString("O"),
            u.IsBanned.ToString().ToLowerInvariant(),
        });
        var bytes = CsvExport.Build(["UserId", "DisplayName", "Email", "Plan", "PlanSource", "CreatedAt", "LastLoginAt", "IsBanned"], rows);
        return TypedResults.Bytes(bytes, "text/csv", $"users-{DateOnly.FromDateTime(DateTime.UtcNow)}.csv");
    }

    private static async Task<IResult> ExportAuditLogAsync(
        string? action,
        IAuditLogStore auditStore,
        CancellationToken cancellationToken)
    {
        var actionFilter = Enum.TryParse<AdminAction>(action, ignoreCase: true, out var a) ? a : (AdminAction?)null;
        var entries = await auditStore.ListAllAsync(actionFilter, cancellationToken);
        var rows = entries.Select(e => new string[]
        {
            e.Id.ToString(),
            e.Timestamp.ToString("O"),
            e.AdminEmail ?? string.Empty,
            ToCamelCase(e.Action.ToString()),
            e.TargetEmail ?? string.Empty,
            e.Payload ?? string.Empty,
        });
        var bytes = CsvExport.Build(["Id", "Timestamp", "AdminEmail", "Action", "TargetEmail", "Payload"], rows);
        return TypedResults.Bytes(bytes, "text/csv", $"audit-log-{DateOnly.FromDateTime(DateTime.UtcNow)}.csv");
    }

    private static async Task<IResult> ExportCreditsAsync(
        ICreditAdjustmentStore creditStore,
        CancellationToken cancellationToken)
    {
        var adjustments = await creditStore.ListAllAsync(cancellationToken);
        var rows = adjustments.Select(a => new string[]
        {
            a.Id.ToString(),
            a.AdjustedAt.ToString("O"),
            a.UserId.ToString(),
            a.UserEmail ?? string.Empty,
            a.Amount.ToString(),
            a.Reason,
            a.AdjustedBy.ToString(),
        });
        var bytes = CsvExport.Build(["Id", "AdjustedAt", "UserId", "UserEmail", "Amount", "Reason", "AdjustedBy"], rows);
        return TypedResults.Bytes(bytes, "text/csv", $"credits-{DateOnly.FromDateTime(DateTime.UtcNow)}.csv");
    }

    private static async Task<Ok<DashboardStatsResponse>> GetStatsAsync(
        IDashboardStatsStore statsStore,
        CancellationToken cancellationToken)
    {
        var stats = await statsStore.GetAsync(cancellationToken);
        return TypedResults.Ok(new DashboardStatsResponse(
            stats.DailyActiveUsers, stats.WeeklyActiveUsers, stats.MonthlyActiveUsers,
            stats.TotalUsers, stats.SignupsLast30Days, stats.ChurnedLast30Days,
            stats.AiSpendThisMonthUsd, stats.CreditsConsumedThisMonth,
            stats.ActiveSubscriptions,
            stats.SubscribersByPlan.ToDictionary(kv => kv.Key.ToString().ToLowerInvariant(), kv => kv.Value),
            stats.GeneratedAt));
    }

    // ── Feature flags ────────────────────────────────────────────────────

    private static async Task<Ok<IReadOnlyList<FlagResponse>>> ListFlagsAsync(
        FeatureFlagService flags,
        CancellationToken cancellationToken)
    {
        var list = await flags.ListAsync(cancellationToken);
        return TypedResults.Ok((IReadOnlyList<FlagResponse>)[.. list.Select(f => new FlagResponse(f.Name, f.EnabledGlobally, f.Description, f.UpdatedAt, f.OverrideCount))]);
    }

    private static async Task<Results<Ok<FlagResponse>, ProblemHttpResult>> UpsertFlagAsync(
        string name,
        FlagRequest request,
        HttpContext context,
        FeatureFlagService flags,
        CancellationToken cancellationToken)
    {
        var normalized = name.Trim().ToLowerInvariant();
        if (normalized.Length == 0 || normalized.Length > 64
            || !normalized.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
        {
            return ApiProblems.Validation("name", "Must be 1–64 lowercase alphanumeric characters or underscores.");
        }

        context.User.TryGetUserId(out var adminId);
        var (flag, _) = await flags.UpsertAsync(adminId, normalized, request.Description ?? string.Empty, request.Enabled ?? false, cancellationToken);
        return TypedResults.Ok(new FlagResponse(flag.Name, flag.EnabledGlobally, flag.Description, flag.UpdatedAt, flag.OverrideCount));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteFlagAsync(
        string name,
        HttpContext context,
        FeatureFlagService flags,
        CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        return await flags.DeleteAsync(adminId, name.Trim().ToLowerInvariant(), cancellationToken)
            ? TypedResults.NoContent()
            : ApiProblems.WithCode(StatusCodes.Status404NotFound, "FLAG_NOT_FOUND", "This flag does not exist.");
    }

    private static async Task<Ok<IReadOnlyList<FlagOverrideResponse>>> ListFlagOverridesAsync(
        string name,
        FeatureFlagService flags,
        CancellationToken cancellationToken)
    {
        var list = await flags.ListOverridesAsync(name.Trim().ToLowerInvariant(), cancellationToken);
        return TypedResults.Ok((IReadOnlyList<FlagOverrideResponse>)[.. list.Select(o => new FlagOverrideResponse(o.FlagName, o.UserId, o.UserEmail, o.Enabled, o.SetAt))]);
    }

    private static async Task<NoContent> SetFlagOverrideAsync(
        string name,
        Guid userId,
        FlagOverrideRequest request,
        HttpContext context,
        FeatureFlagService flags,
        CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        await flags.SetOverrideAsync(adminId, name.Trim().ToLowerInvariant(), userId, request.Enabled ?? false, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RemoveFlagOverrideAsync(
        string name,
        Guid userId,
        HttpContext context,
        FeatureFlagService flags,
        CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        return await flags.RemoveOverrideAsync(adminId, name.Trim().ToLowerInvariant(), userId, cancellationToken)
            ? TypedResults.NoContent()
            : ApiProblems.WithCode(StatusCodes.Status404NotFound, "OVERRIDE_NOT_FOUND", "This override does not exist.");
    }

    // ── Broadcast banners ────────────────────────────────────────────────

    private static async Task<Ok<IReadOnlyList<BannerResponse>>> ListBannersAsync(
        BannerService banners,
        CancellationToken cancellationToken)
    {
        var list = await banners.ListAllAsync(cancellationToken);
        return TypedResults.Ok((IReadOnlyList<BannerResponse>)[.. list.Select(ToBannerResponse)]);
    }

    private static async Task<Results<Created<BannerResponse>, ProblemHttpResult>> CreateBannerAsync(
        BannerRequest request,
        HttpContext context,
        BannerService banners,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 100)
            return ApiProblems.Validation("title", "Required and must be 1–100 characters.");
        if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > 500)
            return ApiProblems.Validation("message", "Required and must be 1–500 characters.");
        if (!Enum.TryParse<BannerVariant>(request.Variant, ignoreCase: true, out var variant))
            return ApiProblems.Validation("variant", "Must be info, warning, maintenance or changelog.");
        if (request.StartsAt is null)
            return ApiProblems.Validation("startsAt", "Required.");

        Plan? targetPlan = null;
        if (!string.IsNullOrWhiteSpace(request.TargetPlan))
        {
            if (!Enum.TryParse<Plan>(request.TargetPlan, ignoreCase: true, out var parsedPlan))
                return ApiProblems.Validation("targetPlan", "Must be starter, pro, elite or ultimate.");
            targetPlan = parsedPlan;
        }

        context.User.TryGetUserId(out var adminId);
        var view = await banners.CreateAsync(
            adminId,
            request.Title.Trim(),
            request.Message.Trim(),
            variant,
            targetPlan,
            request.IsDismissable ?? true,
            request.StartsAt.Value,
            request.ExpiresAt,
            request.IsActive ?? true,
            cancellationToken);

        return TypedResults.Created($"/api/admin/banners/{view.Id}", ToBannerResponse(view));
    }

    private static async Task<Results<Ok<BannerResponse>, ProblemHttpResult>> UpdateBannerAsync(
        Guid id,
        BannerRequest request,
        HttpContext context,
        BannerService banners,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 100)
            return ApiProblems.Validation("title", "Required and must be 1–100 characters.");
        if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > 500)
            return ApiProblems.Validation("message", "Required and must be 1–500 characters.");
        if (!Enum.TryParse<BannerVariant>(request.Variant, ignoreCase: true, out var variant))
            return ApiProblems.Validation("variant", "Must be info, warning, maintenance or changelog.");
        if (request.StartsAt is null)
            return ApiProblems.Validation("startsAt", "Required.");

        Plan? targetPlan = null;
        if (!string.IsNullOrWhiteSpace(request.TargetPlan))
        {
            if (!Enum.TryParse<Plan>(request.TargetPlan, ignoreCase: true, out var parsedPlan))
                return ApiProblems.Validation("targetPlan", "Must be starter, pro, elite or ultimate.");
            targetPlan = parsedPlan;
        }

        context.User.TryGetUserId(out var adminId);
        var view = await banners.UpdateAsync(
            adminId,
            id,
            request.Title.Trim(),
            request.Message.Trim(),
            variant,
            targetPlan,
            request.IsDismissable ?? true,
            request.StartsAt.Value,
            request.ExpiresAt,
            request.IsActive ?? true,
            cancellationToken);

        return view is null
            ? ApiProblems.WithCode(StatusCodes.Status404NotFound, "BANNER_NOT_FOUND", "This banner does not exist.")
            : TypedResults.Ok(ToBannerResponse(view));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteBannerAsync(
        Guid id,
        HttpContext context,
        BannerService banners,
        CancellationToken cancellationToken)
    {
        context.User.TryGetUserId(out var adminId);
        return await banners.DeleteAsync(adminId, id, cancellationToken)
            ? TypedResults.NoContent()
            : ApiProblems.WithCode(StatusCodes.Status404NotFound, "BANNER_NOT_FOUND", "This banner does not exist.");
    }

    private static BannerResponse ToBannerResponse(BannerView v) =>
        new(v.Id, v.Title, v.Message,
            ToCamelCase(v.Variant.ToString()),
            v.TargetPlan is { } p ? p.ToString().ToLowerInvariant() : null,
            v.IsDismissable, v.StartsAt, v.ExpiresAt, v.IsActive,
            v.CreatedAt, v.UpdatedAt);

    // ── Impersonation ────────────────────────────────────────────────────

    private static async Task<Results<NoContent, ProblemHttpResult>> StartImpersonationAsync(
        Guid userId,
        HttpContext context,
        AdminService admin,
        ILocalAccountStore accounts,
        AdminOptions admins,
        CancellationToken cancellationToken)
    {
        context.User.TryGetRealUserId(out var adminId);

        if (context.User.IsImpersonating())
            return ApiProblems.WithCode(StatusCodes.Status409Conflict, "ALREADY_IMPERSONATING", "Stop the current impersonation first.");

        var target = await accounts.FindUserAsync(userId, cancellationToken);
        if (target is null)
            return ApiProblems.WithCode(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "This account does not exist.");

        if (admins.IsAdminEmail(target.Email))
            return ApiProblems.WithCode(StatusCodes.Status403Forbidden, "CANNOT_IMPERSONATE_ADMIN", "Cannot impersonate another administrator.");

        var identity = (ClaimsIdentity)context.User.Identity!;
        identity.AddClaim(new Claim(AuthenticationSetup.ImpersonatedUserIdClaim, userId.ToString()));
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, context.User);

        await admin.AuditAsync(adminId, AdminAction.ImpersonationStarted, userId, null, cancellationToken);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> StopImpersonationAsync(
        HttpContext context,
        AdminService admin,
        CancellationToken cancellationToken)
    {
        if (!context.User.IsImpersonating())
            return ApiProblems.WithCode(StatusCodes.Status400BadRequest, "NOT_IMPERSONATING", "No active impersonation.");

        context.User.TryGetRealUserId(out var adminId);
        var impersonatedClaim = context.User.FindFirst(AuthenticationSetup.ImpersonatedUserIdClaim);
        Guid.TryParse(impersonatedClaim?.Value, out var targetId);

        var identity = (ClaimsIdentity)context.User.Identity!;
        identity.RemoveClaim(impersonatedClaim!);
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, context.User);

        await admin.AuditAsync(adminId, AdminAction.ImpersonationStopped, targetId, null, cancellationToken);

        return TypedResults.NoContent();
    }

    // ── AI prompts (read-only viewer) ──

    private static Ok<IReadOnlyList<PromptBlockResponse>> ListPromptsAsync(IPromptRegistry registry)
    {
        var blocks = registry.ListBlocks()
            .Select(b => new PromptBlockResponse(b.Name, b.Category, b.Text))
            .ToList();
        return TypedResults.Ok<IReadOnlyList<PromptBlockResponse>>(blocks);
    }

    private static Results<Ok<PromptPreviewResponse>, BadRequest> PreviewPromptAsync(
        PromptPreviewRequest request,
        IPromptRegistry registry)
    {
        if (string.IsNullOrWhiteSpace(request.TaskName))
        {
            return TypedResults.BadRequest();
        }

        var result = registry.PreviewTask(
            request.TaskName,
            request.StakesLevel ?? "low",
            request.Format ?? "six_max");

        return result is null
            ? TypedResults.BadRequest()
            : TypedResults.Ok(new PromptPreviewResponse(result.TaskName, result.AssembledInstructions));
    }

    private static string ToCamelCase(string value) =>
        value is { Length: > 0 } ? char.ToLowerInvariant(value[0]) + value[1..] : value;

    /// <summary>Signed in (fallback policy) and listed as administrator.</summary>
    private sealed class AdminOnlyFilter(PlanAccess plans) : IEndpointFilter
    {
        public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
        {
            var http = context.HttpContext;
            // Always check the real identity: TryGetUserId would resolve to the impersonated user during impersonation,
            // which would prevent the stop-impersonation endpoint from working.
            if (!http.User.TryGetRealUserId(out var userId))
            {
                return TypedResults.Unauthorized();
            }

            return await plans.IsAdminAsync(userId, http.RequestAborted)
                ? await next(context)
                : ApiProblems.WithCode(StatusCodes.Status403Forbidden, "ADMIN_REQUIRED", "Administrators only.");
        }
    }
}
