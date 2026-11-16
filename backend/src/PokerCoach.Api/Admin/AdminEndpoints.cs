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
        group.MapGet("/users/{userId:guid}", GetUserDetailAsync);
        group.MapPost("/users/{userId:guid}/credits", AdjustCreditsAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapPut("/users/{userId:guid}/ban", BanUserAsync).AddEndpointFilter<AntiforgeryValidationFilter>();
        group.MapDelete("/users/{userId:guid}/ban", UnbanUserAsync).AddEndpointFilter<AntiforgeryValidationFilter>();

        // Audit log
        group.MapGet("/audit-log", GetAuditLogAsync);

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

    private static string ToCamelCase(string value) =>
        value is { Length: > 0 } ? char.ToLowerInvariant(value[0]) + value[1..] : value;

    /// <summary>Signed in (fallback policy) and listed as administrator.</summary>
    private sealed class AdminOnlyFilter(PlanAccess plans) : IEndpointFilter
    {
        public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
        {
            var http = context.HttpContext;
            if (!http.User.TryGetUserId(out var userId))
            {
                return TypedResults.Unauthorized();
            }

            return await plans.IsAdminAsync(userId, http.RequestAborted)
                ? await next(context)
                : ApiProblems.WithCode(StatusCodes.Status403Forbidden, "ADMIN_REQUIRED", "Administrators only.");
        }
    }
}
