import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import {
  ChevronLeft,
  ChevronRight,
  Coins,
  Cpu,
  ExternalLink,
  Gift,
  Mail,
  ScrollText,
  Search,
  ShieldBan,
  ShieldCheck,
  Trash2,
  Users,
} from 'lucide';
import { firstValueFrom } from 'rxjs';

import { BillingInterval, PaidPlan, SubscriptionStatus } from '../../core/billing/billing.service';
import { Button } from '../../shared/ui/button/button';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';

// Mirrors backend/src/PokerCoach.Api/Admin (ADR-0015).

interface Grant {
  readonly userId: string;
  readonly displayName: string;
  readonly email: string | null;
  readonly plan: PaidPlan;
  readonly reason: string;
  readonly endsAt: string | null;
  readonly grantedAt: string;
}

interface Subscriber {
  readonly userId: string;
  readonly displayName: string;
  readonly email: string | null;
  readonly status: SubscriptionStatus | null;
  readonly tier: PaidPlan | null;
  readonly interval: BillingInterval | null;
  readonly currentPeriodEnd: string | null;
  readonly cancelAtPeriodEnd: boolean;
  readonly stripeUrl: string;
}

type AiTask = 'leakExplanation' | 'weekReview' | 'tournamentDebrief';

interface AiTaskUsage {
  readonly task: AiTask;
  readonly billed: number;
  readonly failed: number;
  readonly unknownCost: number;
  readonly credits: number;
  readonly costUsd: number;
  readonly costPerCreditUsd: number | null;
}

/** The month's AI spend against the budget (ADR-0017). */
interface AiUsage {
  readonly monthStart: string;
  readonly budgetUsd: number;
  readonly spendUsd: number;
  readonly openReservationsUsd: number;
  readonly tasks: readonly AiTaskUsage[];
  readonly topUsers: readonly {
    readonly userId: string | null;
    readonly email: string | null;
    readonly credits: number;
    readonly costUsd: number;
  }[];
}

/** Share of the budget from which the meter turns to a warning, as the server's log alert. */
const AI_ALERT_SHARE = 0.8;

interface InvitationItem {
  readonly id: string;
  readonly email: string;
  readonly plan: PaidPlan;
  readonly reason: string;
  readonly grantEndsAt: string | null;
  readonly expiresAt: string;
  readonly acceptedAt: string | null;
  readonly createdAt: string;
}

interface Overview {
  readonly grants: readonly Grant[];
  readonly subscribers: readonly Subscriber[];
  readonly invitations: readonly InvitationItem[];
}

// ── User management types ──

type PlanFilter = '' | 'starter' | PaidPlan;
type StatusFilter = '' | 'active' | 'banned';
type PlanSource = 'billingOff' | 'starter' | 'subscription' | 'grant' | 'admin';

interface AdminUserSummary {
  readonly userId: string;
  readonly displayName: string;
  readonly email: string | null;
  readonly plan: PlanFilter;
  readonly planSource: PlanSource;
  readonly createdAt: string;
  readonly lastLoginAt: string;
  readonly isBanned: boolean;
}

interface AdminUserDetail extends AdminUserSummary {
  readonly creditsUsedThisMonth: number;
  readonly monthlyCredits: number;
  readonly purchasedCreditsBalance: number;
  readonly manualCreditsBalance: number;
  readonly grant: Grant | null;
  readonly subscription: Subscriber | null;
  readonly creditAdjustments: readonly CreditAdjustmentItem[];
}

interface AdminUserPage {
  readonly items: readonly AdminUserSummary[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

interface CreditAdjustmentItem {
  readonly id: string;
  readonly amount: number;
  readonly reason: string;
  readonly adjustedBy: string;
  readonly adjustedAt: string;
}

type AdminActionType =
  | 'grantCreated'
  | 'grantRevoked'
  | 'invitationSent'
  | 'invitationDeleted'
  | 'creditAdjusted'
  | 'userBanned'
  | 'userUnbanned';

interface AuditLogEntry {
  readonly id: string;
  readonly adminUserId: string;
  readonly adminEmail: string | null;
  readonly action: AdminActionType;
  readonly targetUserId: string | null;
  readonly targetEmail: string | null;
  readonly payload: string | null;
  readonly timestamp: string;
}

interface AuditLogPage {
  readonly items: readonly AuditLogEntry[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

const ADMIN_ERRORS = new Set([
  'USER_NOT_FOUND',
  'VALIDATION_FAILED',
  'ADMIN_REQUIRED',
  'ALREADY_REGISTERED',
  'INVITATION_NOT_FOUND',
  'ALREADY_BANNED',
  'NOT_BANNED',
  'INVALID_AMOUNT',
  'WOULD_GO_NEGATIVE',
]);

/**
 * Administration (ADR-0015): give Pro without payment (partners, friends, a support gesture) and see who
 * pays. Refunds, cancellations and coupons stay in the Stripe dashboard, one click away per subscriber.
 */
@Component({
  selector: 'app-admin-page',
  imports: [TranslocoDirective, PageHeader, Button, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter' },
  templateUrl: './admin-page.html',
  styleUrl: './admin-page.scss',
})
export class AdminPage {
  private readonly http = inject(HttpClient);
  private readonly language = toSignal(inject(TranslocoService).langChanges$, {
    initialValue: inject(TranslocoService).getActiveLang(),
  });

  protected readonly icons = {
    ChevronLeft,
    ChevronRight,
    Coins,
    Cpu,
    ExternalLink,
    Gift,
    Mail,
    ScrollText,
    Search,
    ShieldBan,
    ShieldCheck,
    Trash2,
    Users,
  };
  protected readonly aiUsage = signal<AiUsage | null>(null);
  protected readonly aiShare = computed(() => {
    const usage = this.aiUsage();
    return usage && usage.budgetUsd > 0 ? usage.spendUsd / usage.budgetUsd : 0;
  });
  protected readonly aiAlert = computed(() => this.aiShare() >= AI_ALERT_SHARE);
  protected readonly aiUnknown = computed(
    () => this.aiUsage()?.tasks.reduce((sum, t) => sum + t.unknownCost, 0) ?? 0,
  );
  protected readonly overview = signal<Overview | null>(null);
  protected readonly loadFailed = signal(false);

  protected readonly email = signal('');
  protected readonly reason = signal('');
  protected readonly plan = signal<PaidPlan>('pro');
  /** yyyy-mm-dd from the date input; empty: until revoked. */
  protected readonly endsOn = signal('');
  protected readonly saving = signal(false);
  protected readonly grantError = signal('');
  protected readonly granted = signal('');
  /** The grant whose revocation awaits a second click. */
  protected readonly confirmingRevoke = signal<string | null>(null);

  // Invitation form
  protected readonly invEmail = signal('');
  protected readonly invReason = signal('');
  protected readonly invPlan = signal<PaidPlan>('pro');
  protected readonly invGrantEndsOn = signal('');
  protected readonly invSaving = signal(false);
  protected readonly invError = signal('');
  protected readonly invSent = signal('');
  protected readonly confirmingDeleteInv = signal<string | null>(null);

  // ── User management ──
  protected readonly userSearch = signal('');
  protected readonly userPlanFilter = signal<PlanFilter>('');
  protected readonly userStatusFilter = signal<StatusFilter>('');
  protected readonly userPage = signal(1);
  protected readonly userPageSize = 20;
  protected readonly usersResult = signal<AdminUserPage | null>(null);
  protected readonly usersLoading = signal(false);
  protected readonly totalUserPages = computed(() => {
    const result = this.usersResult();
    return result ? Math.ceil(result.totalCount / result.pageSize) : 0;
  });

  // User detail
  protected readonly selectedUser = signal<AdminUserDetail | null>(null);
  protected readonly userDetailLoading = signal(false);
  protected readonly confirmingBan = signal<string | null>(null);
  protected readonly confirmingUnban = signal<string | null>(null);
  protected readonly userError = signal('');

  // Credit adjustment
  protected readonly creditAmount = signal(0);
  protected readonly creditReason = signal('');
  protected readonly creditSaving = signal(false);
  protected readonly creditError = signal('');
  protected readonly creditDone = signal('');

  // ── Audit log ──
  protected readonly auditEntries = signal<AuditLogPage | null>(null);
  protected readonly auditPage = signal(1);
  protected readonly auditPageSize = 20;
  protected readonly auditActionFilter = signal<AdminActionType | ''>('');
  protected readonly auditLoading = signal(false);
  protected readonly totalAuditPages = computed(() => {
    const result = this.auditEntries();
    return result ? Math.ceil(result.totalCount / result.pageSize) : 0;
  });

  /** Which tab is active: 'overview' (grants/subs/AI), 'users', or 'audit'. */
  protected readonly activeTab = signal<'overview' | 'users' | 'audit'>('overview');

  constructor() {
    void this.load();
  }

  protected value(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected date(iso: string | null): string {
    return iso
      ? new Intl.DateTimeFormat(this.language(), { dateStyle: 'medium' }).format(new Date(iso))
      : '—';
  }

  protected usd(amount: number | null, digits = 2): string {
    return amount === null
      ? '—'
      : new Intl.NumberFormat(this.language(), {
          style: 'currency',
          currency: 'USD',
          minimumFractionDigits: digits,
          maximumFractionDigits: digits,
        }).format(amount);
  }

  protected month(iso: string): string {
    return new Intl.DateTimeFormat(this.language(), {
      month: 'long',
      year: 'numeric',
      timeZone: 'UTC',
    }).format(new Date(iso));
  }

  protected async grant(event: Event): Promise<void> {
    event.preventDefault();
    if (this.saving()) {
      return;
    }
    this.saving.set(true);
    this.grantError.set('');
    this.granted.set('');
    // An end date means "through that day": the access closes at the end of it, in the admin's time zone.
    const endsAt = this.endsOn() ? new Date(`${this.endsOn()}T23:59:59`).toISOString() : null;
    try {
      await firstValueFrom(
        this.http.put('/api/admin/grants', {
          email: this.email().trim(),
          plan: this.plan(),
          reason: this.reason().trim(),
          endsAt,
        }),
      );
      this.granted.set(this.email().trim());
      this.email.set('');
      this.reason.set('');
      this.plan.set('pro');
      this.endsOn.set('');
      await this.load();
    } catch (error) {
      this.grantError.set(errorCode(error));
    } finally {
      this.saving.set(false);
    }
  }

  protected async revoke(grant: Grant): Promise<void> {
    if (this.confirmingRevoke() !== grant.userId) {
      this.confirmingRevoke.set(grant.userId);
      return;
    }
    this.confirmingRevoke.set(null);
    try {
      await firstValueFrom(this.http.delete(`/api/admin/grants/${grant.userId}`));
    } finally {
      await this.load();
    }
  }

  protected async invite(event: Event): Promise<void> {
    event.preventDefault();
    if (this.invSaving()) {
      return;
    }
    this.invSaving.set(true);
    this.invError.set('');
    this.invSent.set('');
    const grantEndsAt = this.invGrantEndsOn()
      ? new Date(`${this.invGrantEndsOn()}T23:59:59`).toISOString()
      : null;
    try {
      await firstValueFrom(
        this.http.post('/api/admin/invitations', {
          email: this.invEmail().trim(),
          plan: this.invPlan(),
          reason: this.invReason().trim(),
          grantEndsAt,
        }),
      );
      this.invSent.set(this.invEmail().trim());
      this.invEmail.set('');
      this.invReason.set('');
      this.invPlan.set('pro');
      this.invGrantEndsOn.set('');
      await this.load();
    } catch (error) {
      this.invError.set(errorCode(error));
    } finally {
      this.invSaving.set(false);
    }
  }

  protected async deleteInvitation(inv: InvitationItem): Promise<void> {
    if (this.confirmingDeleteInv() !== inv.id) {
      this.confirmingDeleteInv.set(inv.id);
      return;
    }
    this.confirmingDeleteInv.set(null);
    try {
      await firstValueFrom(this.http.delete(`/api/admin/invitations/${inv.id}`));
    } finally {
      await this.load();
    }
  }

  protected isExpired(inv: InvitationItem): boolean {
    return !inv.acceptedAt && new Date(inv.expiresAt) < new Date();
  }

  // ── Tab navigation ──

  protected switchTab(tab: 'overview' | 'users' | 'audit'): void {
    this.activeTab.set(tab);
    if (tab === 'users' && !this.usersResult()) {
      void this.searchUsers();
    }
    if (tab === 'audit' && !this.auditEntries()) {
      void this.loadAuditLog();
    }
  }

  // ── User management ──

  protected async searchUsers(): Promise<void> {
    this.usersLoading.set(true);
    this.selectedUser.set(null);
    try {
      let params = new HttpParams().set('page', this.userPage()).set('pageSize', this.userPageSize);
      const q = this.userSearch().trim();
      if (q) params = params.set('search', q);
      const plan = this.userPlanFilter();
      if (plan) params = params.set('plan', plan);
      const status = this.userStatusFilter();
      if (status === 'banned') params = params.set('banned', 'true');
      else if (status === 'active') params = params.set('banned', 'false');

      const result = await firstValueFrom(
        this.http.get<AdminUserPage>('/api/admin/users', { params }),
      );
      this.usersResult.set(result);
    } catch {
      this.usersResult.set(null);
    } finally {
      this.usersLoading.set(false);
    }
  }

  protected onUserSearch(): void {
    this.userPage.set(1);
    void this.searchUsers();
  }

  protected userPagePrev(): void {
    if (this.userPage() > 1) {
      this.userPage.update((p) => p - 1);
      void this.searchUsers();
    }
  }

  protected userPageNext(): void {
    if (this.userPage() < this.totalUserPages()) {
      this.userPage.update((p) => p + 1);
      void this.searchUsers();
    }
  }

  protected async selectUser(userId: string): Promise<void> {
    this.userDetailLoading.set(true);
    this.userError.set('');
    this.creditDone.set('');
    this.creditError.set('');
    this.creditAmount.set(0);
    this.creditReason.set('');
    this.confirmingBan.set(null);
    this.confirmingUnban.set(null);
    try {
      const detail = await firstValueFrom(
        this.http.get<AdminUserDetail>(`/api/admin/users/${userId}`),
      );
      this.selectedUser.set(detail);
    } catch {
      this.userError.set('unknown');
    } finally {
      this.userDetailLoading.set(false);
    }
  }

  protected closeUserDetail(): void {
    this.selectedUser.set(null);
  }

  // ── Credit adjustment ──

  protected async adjustCredits(event: Event): Promise<void> {
    event.preventDefault();
    const user = this.selectedUser();
    if (!user || this.creditSaving()) return;
    this.creditSaving.set(true);
    this.creditError.set('');
    this.creditDone.set('');
    try {
      await firstValueFrom(
        this.http.post(`/api/admin/users/${user.userId}/credits`, {
          amount: this.creditAmount(),
          reason: this.creditReason().trim(),
        }),
      );
      this.creditDone.set(String(this.creditAmount()));
      this.creditAmount.set(0);
      this.creditReason.set('');
      // Refresh user detail
      await this.selectUser(user.userId);
    } catch (error) {
      this.creditError.set(errorCode(error));
    } finally {
      this.creditSaving.set(false);
    }
  }

  // ── Ban / Unban ──

  protected async banUser(user: AdminUserDetail): Promise<void> {
    if (this.confirmingBan() !== user.userId) {
      this.confirmingBan.set(user.userId);
      this.confirmingUnban.set(null);
      return;
    }
    this.confirmingBan.set(null);
    this.userError.set('');
    try {
      await firstValueFrom(this.http.put(`/api/admin/users/${user.userId}/ban`, {}));
      await this.selectUser(user.userId);
      void this.searchUsers();
    } catch (error) {
      this.userError.set(errorCode(error));
    }
  }

  protected async unbanUser(user: AdminUserDetail): Promise<void> {
    if (this.confirmingUnban() !== user.userId) {
      this.confirmingUnban.set(user.userId);
      this.confirmingBan.set(null);
      return;
    }
    this.confirmingUnban.set(null);
    this.userError.set('');
    try {
      await firstValueFrom(this.http.delete(`/api/admin/users/${user.userId}/ban`));
      await this.selectUser(user.userId);
      void this.searchUsers();
    } catch (error) {
      this.userError.set(errorCode(error));
    }
  }

  // ── Audit log ──

  protected async loadAuditLog(): Promise<void> {
    this.auditLoading.set(true);
    try {
      let params = new HttpParams()
        .set('page', this.auditPage())
        .set('pageSize', this.auditPageSize);
      const action = this.auditActionFilter();
      if (action) params = params.set('action', action);

      const result = await firstValueFrom(
        this.http.get<AuditLogPage>('/api/admin/audit-log', { params }),
      );
      this.auditEntries.set(result);
    } catch {
      this.auditEntries.set(null);
    } finally {
      this.auditLoading.set(false);
    }
  }

  protected onAuditFilterChange(): void {
    this.auditPage.set(1);
    void this.loadAuditLog();
  }

  protected auditPagePrev(): void {
    if (this.auditPage() > 1) {
      this.auditPage.update((p) => p - 1);
      void this.loadAuditLog();
    }
  }

  protected auditPageNext(): void {
    if (this.auditPage() < this.totalAuditPages()) {
      this.auditPage.update((p) => p + 1);
      void this.loadAuditLog();
    }
  }

  private async load(): Promise<void> {
    try {
      // The AI usage is a bonus: its failure must not hide the grants and subscribers.
      const [overview, aiUsage] = await Promise.all([
        firstValueFrom(this.http.get<Overview>('/api/admin')),
        firstValueFrom(this.http.get<AiUsage>('/api/admin/ai-usage')).catch(() => null),
      ]);
      this.overview.set(overview);
      this.aiUsage.set(aiUsage);
      this.loadFailed.set(false);
    } catch {
      this.loadFailed.set(true);
    }
  }
}

function errorCode(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const code = (error.error as { code?: unknown } | null)?.code;
    if (typeof code === 'string' && ADMIN_ERRORS.has(code)) {
      return code;
    }
    return error.status === 0 ? 'network' : 'unknown';
  }
  return 'unknown';
}
