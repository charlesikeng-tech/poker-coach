import { SlicePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import {
  Activity,
  ChevronLeft,
  ChevronRight,
  Code,
  Coins,
  Cpu,
  Download,
  ExternalLink,
  Flag,
  Gift,
  Mail,
  Megaphone,
  Plus,
  ScrollText,
  Search,
  ShieldBan,
  ShieldCheck,
  ToggleLeft,
  ToggleRight,
  Trash2,
  Users,
} from 'lucide';
import { firstValueFrom } from 'rxjs';

import { BillingInterval, PaidPlan, SubscriptionStatus } from '../../core/billing/billing.service';
import { Button } from '../../shared/ui/button/button';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';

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

type AiTask =
  | 'leakExplanation'
  | 'weekReview'
  | 'tournamentDebrief'
  | 'cashDebrief'
  | 'bankrollCoach'
  | 'monthlyReport'
  | 'tournamentSelection'
  | 'strategyPlan'
  | 'playerProfile'
  | 'handCommentary'
  | 'opponentCoaching'
  | 'phaseStrategy'
  | 'hudNote'
  | 'hudExploitTips'
  | 'spinSessionDebrief'
  | 'coachingQa';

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

// ── Dashboard stats ──

interface DashboardStatsResponse {
  readonly dau: number;
  readonly wau: number;
  readonly mau: number;
  readonly totalUsers: number;
  readonly signupsLast30Days: number;
  readonly churnedLast30Days: number;
  readonly aiSpendThisMonthUsd: number;
  readonly creditsConsumedThisMonth: number;
  readonly activeSubscriptions: number;
  readonly subscribersByPlan: Record<string, number>;
  readonly generatedAt: string;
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

// ── Feature flags types ──

interface FlagItem {
  readonly name: string;
  readonly enabledGlobally: boolean;
  readonly description: string;
  readonly updatedAt: string;
  readonly overrideCount: number;
}

interface FlagOverrideItem {
  readonly flagName: string;
  readonly userId: string;
  readonly userEmail: string | null;
  readonly enabled: boolean;
  readonly setAt: string;
}

// ── Broadcast banners types ──

interface BannerItem {
  readonly id: string;
  readonly title: string;
  readonly message: string;
  readonly variant: string;
  readonly targetPlan: string | null;
  readonly isDismissable: boolean;
  readonly startsAt: string;
  readonly expiresAt: string | null;
  readonly isActive: boolean;
  readonly createdAt: string;
  readonly updatedAt: string;
}

// ── AI prompt types ──

interface PromptBlock {
  readonly name: string;
  readonly category: string;
  readonly text: string;
}

interface PromptPreview {
  readonly taskName: string;
  readonly assembledInstructions: string;
}

type AdminActionType =
  | 'grantCreated'
  | 'grantRevoked'
  | 'invitationSent'
  | 'invitationDeleted'
  | 'creditAdjusted'
  | 'userBanned'
  | 'userUnbanned'
  | 'flagCreated'
  | 'flagUpdated'
  | 'flagDeleted'
  | 'flagOverrideSet'
  | 'flagOverrideRemoved'
  | 'impersonationStarted'
  | 'impersonationStopped'
  | 'bannerCreated'
  | 'bannerUpdated'
  | 'bannerDeleted';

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
  'FLAG_NOT_FOUND',
  'INVALID_FLAG_NAME',
  'CANNOT_IMPERSONATE_ADMIN',
  'ALREADY_IMPERSONATING',
  'NOT_IMPERSONATING',
  'IMPERSONATION_READONLY',
  'BANNER_NOT_FOUND',
  'INVALID_BANNER',
]);

/**
 * Administration (ADR-0015): give Pro without payment (partners, friends, a support gesture) and see who
 * pays. Refunds, cancellations and coupons stay in the Stripe dashboard, one click away per subscriber.
 */
@Component({
  selector: 'app-admin-page',
  imports: [SlicePipe, TranslocoDirective, PageHeader, Button, Icon, Spotlight],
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
    Activity,
    ChevronLeft,
    ChevronRight,
    Code,
    Coins,
    Cpu,
    Download,
    ExternalLink,
    Flag,
    Gift,
    Mail,
    Megaphone,
    Plus,
    ScrollText,
    Search,
    ShieldBan,
    ShieldCheck,
    ToggleLeft,
    ToggleRight,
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
  protected readonly dashboardStats = signal<DashboardStatsResponse | null>(null);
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

  // ── Feature flags ──
  protected readonly flags = signal<FlagItem[]>([]);
  protected readonly flagsLoading = signal(false);
  protected readonly selectedFlag = signal<FlagItem | null>(null);
  protected readonly flagOverrides = signal<FlagOverrideItem[]>([]);
  protected readonly flagOverridesLoading = signal(false);
  // Create/edit form
  protected readonly flagName = signal('');
  protected readonly flagDescription = signal('');
  protected readonly flagEnabled = signal(false);
  protected readonly flagSaving = signal(false);
  protected readonly flagError = signal('');
  protected readonly flagDone = signal('');
  protected readonly confirmingDeleteFlag = signal<string | null>(null);
  // Override form
  protected readonly overrideUserId = signal('');
  protected readonly overrideEnabled = signal(true);
  protected readonly overrideSaving = signal(false);

  // ── Broadcast banners ──
  protected readonly adminBanners = signal<BannerItem[]>([]);
  protected readonly bannersLoading = signal(false);
  protected readonly editingBanner = signal<BannerItem | null>(null);
  protected readonly showBannerForm = signal(false);
  protected readonly bannerTitle = signal('');
  protected readonly bannerMessage = signal('');
  protected readonly bannerVariant = signal<string>('info');
  protected readonly bannerTargetPlan = signal<string>('');
  protected readonly bannerDismissable = signal(true);
  protected readonly bannerStartsAt = signal('');
  protected readonly bannerExpiresAt = signal('');
  protected readonly bannerActive = signal(true);
  protected readonly bannerSaving = signal(false);
  protected readonly bannerError = signal('');
  protected readonly bannerDone = signal('');
  protected readonly confirmingDeleteBanner = signal<string | null>(null);

  // ── AI prompts (view-only) ──
  protected readonly promptBlocks = signal<PromptBlock[]>([]);
  protected readonly promptsLoading = signal(false);
  protected readonly selectedPrompt = signal<PromptBlock | null>(null);
  protected readonly promptPreview = signal<PromptPreview | null>(null);
  protected readonly promptPreviewLoading = signal(false);
  protected readonly previewTask = signal('leak_explanation');
  protected readonly previewStakes = signal('low');
  protected readonly previewFormat = signal('six_max');

  // ── Export ──
  protected readonly exporting = signal<string | null>(null);

  /** Which tab is active. */
  protected readonly activeTab = signal<
    'overview' | 'users' | 'audit' | 'flags' | 'banners' | 'prompts'
  >('overview');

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

  protected switchTab(tab: 'overview' | 'users' | 'audit' | 'flags' | 'banners' | 'prompts'): void {
    this.activeTab.set(tab);
    if (tab === 'users' && !this.usersResult()) {
      void this.searchUsers();
    }
    if (tab === 'audit' && !this.auditEntries()) {
      void this.loadAuditLog();
    }
    if (tab === 'flags' && this.flags().length === 0) {
      void this.loadFlags();
    }
    if (tab === 'banners' && this.adminBanners().length === 0) {
      void this.loadBanners();
    }
    if (tab === 'prompts' && this.promptBlocks().length === 0) {
      void this.loadPrompts();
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

  // ── Impersonation ──

  protected async viewAsUser(user: AdminUserDetail): Promise<void> {
    this.userError.set('');
    try {
      await firstValueFrom(this.http.post(`/api/admin/impersonate/${user.userId}`, {}));
      // Full page reload to pick up the new session
      window.location.href = '/';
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

  // ── Feature flags ──

  protected async loadFlags(): Promise<void> {
    this.flagsLoading.set(true);
    try {
      const flags = await firstValueFrom(this.http.get<FlagItem[]>('/api/admin/flags'));
      this.flags.set(flags);
    } catch {
      this.flags.set([]);
    } finally {
      this.flagsLoading.set(false);
    }
  }

  protected async selectFlag(flag: FlagItem): Promise<void> {
    this.selectedFlag.set(flag);
    this.flagName.set(flag.name);
    this.flagDescription.set(flag.description);
    this.flagEnabled.set(flag.enabledGlobally);
    this.flagError.set('');
    this.flagDone.set('');
    this.confirmingDeleteFlag.set(null);
    void this.loadFlagOverrides(flag.name);
  }

  protected clearFlagForm(): void {
    this.selectedFlag.set(null);
    this.flagName.set('');
    this.flagDescription.set('');
    this.flagEnabled.set(false);
    this.flagError.set('');
    this.flagDone.set('');
    this.flagOverrides.set([]);
    this.confirmingDeleteFlag.set(null);
  }

  protected async saveFlag(event: Event): Promise<void> {
    event.preventDefault();
    if (this.flagSaving()) return;
    const name = this.flagName().trim().toLowerCase();
    if (!name) return;
    this.flagSaving.set(true);
    this.flagError.set('');
    this.flagDone.set('');
    try {
      await firstValueFrom(
        this.http.put(`/api/admin/flags/${encodeURIComponent(name)}`, {
          description: this.flagDescription().trim(),
          enabled: this.flagEnabled(),
        }),
      );
      this.flagDone.set(name);
      this.clearFlagForm();
      await this.loadFlags();
    } catch (error) {
      this.flagError.set(errorCode(error));
    } finally {
      this.flagSaving.set(false);
    }
  }

  protected async deleteFlag(flag: FlagItem): Promise<void> {
    if (this.confirmingDeleteFlag() !== flag.name) {
      this.confirmingDeleteFlag.set(flag.name);
      return;
    }
    this.confirmingDeleteFlag.set(null);
    try {
      await firstValueFrom(this.http.delete(`/api/admin/flags/${encodeURIComponent(flag.name)}`));
      this.clearFlagForm();
      await this.loadFlags();
    } catch (error) {
      this.flagError.set(errorCode(error));
    }
  }

  protected async toggleFlag(flag: FlagItem): Promise<void> {
    try {
      await firstValueFrom(
        this.http.put(`/api/admin/flags/${encodeURIComponent(flag.name)}`, {
          description: flag.description,
          enabled: !flag.enabledGlobally,
        }),
      );
      await this.loadFlags();
      if (this.selectedFlag()?.name === flag.name) {
        void this.selectFlag({ ...flag, enabledGlobally: !flag.enabledGlobally });
      }
    } catch (error) {
      this.flagError.set(errorCode(error));
    }
  }

  protected async loadFlagOverrides(flagName: string): Promise<void> {
    this.flagOverridesLoading.set(true);
    try {
      const overrides = await firstValueFrom(
        this.http.get<FlagOverrideItem[]>(
          `/api/admin/flags/${encodeURIComponent(flagName)}/overrides`,
        ),
      );
      this.flagOverrides.set(overrides);
    } catch {
      this.flagOverrides.set([]);
    } finally {
      this.flagOverridesLoading.set(false);
    }
  }

  protected async addOverride(event: Event): Promise<void> {
    event.preventDefault();
    const flag = this.selectedFlag();
    const userId = this.overrideUserId().trim();
    if (!flag || !userId || this.overrideSaving()) return;
    this.overrideSaving.set(true);
    try {
      await firstValueFrom(
        this.http.put(`/api/admin/flags/${encodeURIComponent(flag.name)}/overrides/${userId}`, {
          enabled: this.overrideEnabled(),
        }),
      );
      this.overrideUserId.set('');
      this.overrideEnabled.set(true);
      await this.loadFlagOverrides(flag.name);
      await this.loadFlags();
    } catch (error) {
      this.flagError.set(errorCode(error));
    } finally {
      this.overrideSaving.set(false);
    }
  }

  protected async removeOverride(override: FlagOverrideItem): Promise<void> {
    try {
      await firstValueFrom(
        this.http.delete(
          `/api/admin/flags/${encodeURIComponent(override.flagName)}/overrides/${override.userId}`,
        ),
      );
      await this.loadFlagOverrides(override.flagName);
      await this.loadFlags();
    } catch (error) {
      this.flagError.set(errorCode(error));
    }
  }

  // ── Broadcast banners ──

  protected async loadBanners(): Promise<void> {
    this.bannersLoading.set(true);
    try {
      const banners = await firstValueFrom(this.http.get<BannerItem[]>('/api/admin/banners'));
      this.adminBanners.set(banners);
    } catch {
      this.adminBanners.set([]);
    } finally {
      this.bannersLoading.set(false);
    }
  }

  protected openBannerForm(banner?: BannerItem): void {
    if (banner) {
      this.editingBanner.set(banner);
      this.bannerTitle.set(banner.title);
      this.bannerMessage.set(banner.message);
      this.bannerVariant.set(banner.variant);
      this.bannerTargetPlan.set(banner.targetPlan ?? '');
      this.bannerDismissable.set(banner.isDismissable);
      this.bannerStartsAt.set(banner.startsAt.slice(0, 16));
      this.bannerExpiresAt.set(banner.expiresAt?.slice(0, 16) ?? '');
      this.bannerActive.set(banner.isActive);
    } else {
      this.editingBanner.set(null);
      this.bannerTitle.set('');
      this.bannerMessage.set('');
      this.bannerVariant.set('info');
      this.bannerTargetPlan.set('');
      this.bannerDismissable.set(true);
      this.bannerStartsAt.set(new Date().toISOString().slice(0, 16));
      this.bannerExpiresAt.set('');
      this.bannerActive.set(true);
    }
    this.bannerError.set('');
    this.bannerDone.set('');
    this.showBannerForm.set(true);
  }

  protected closeBannerForm(): void {
    this.showBannerForm.set(false);
    this.editingBanner.set(null);
  }

  protected async saveBanner(event: Event): Promise<void> {
    event.preventDefault();
    if (this.bannerSaving()) return;
    this.bannerSaving.set(true);
    this.bannerError.set('');
    this.bannerDone.set('');
    const body = {
      title: this.bannerTitle().trim(),
      message: this.bannerMessage().trim(),
      variant: this.bannerVariant(),
      targetPlan: this.bannerTargetPlan() || null,
      isDismissable: this.bannerDismissable(),
      startsAt: this.bannerStartsAt() ? new Date(this.bannerStartsAt()).toISOString() : null,
      expiresAt: this.bannerExpiresAt() ? new Date(this.bannerExpiresAt()).toISOString() : null,
      isActive: this.bannerActive(),
    };
    try {
      const editing = this.editingBanner();
      if (editing) {
        await firstValueFrom(this.http.put(`/api/admin/banners/${editing.id}`, body));
      } else {
        await firstValueFrom(this.http.post('/api/admin/banners', body));
      }
      this.bannerDone.set('ok');
      this.closeBannerForm();
      await this.loadBanners();
    } catch (error) {
      this.bannerError.set(errorCode(error));
    } finally {
      this.bannerSaving.set(false);
    }
  }

  protected async deleteBanner(banner: BannerItem): Promise<void> {
    if (this.confirmingDeleteBanner() !== banner.id) {
      this.confirmingDeleteBanner.set(banner.id);
      return;
    }
    this.confirmingDeleteBanner.set(null);
    try {
      await firstValueFrom(this.http.delete(`/api/admin/banners/${banner.id}`));
      await this.loadBanners();
    } catch (error) {
      this.bannerError.set(errorCode(error));
    }
  }

  // ── CSV Export ──

  protected async exportCsv(type: 'users' | 'audit-log' | 'credits'): Promise<void> {
    if (this.exporting()) return;
    this.exporting.set(type);
    try {
      const blob = await firstValueFrom(
        this.http.get(`/api/admin/${type}/export`, { responseType: 'blob' }),
      );
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `${type}-${new Date().toISOString().slice(0, 10)}.csv`;
      a.click();
      URL.revokeObjectURL(url);
    } catch {
      // Silent: export is best-effort
    } finally {
      this.exporting.set(null);
    }
  }

  // ── AI Prompts (view-only) ──

  protected async loadPrompts(): Promise<void> {
    this.promptsLoading.set(true);
    try {
      const blocks = await firstValueFrom(this.http.get<PromptBlock[]>('/api/admin/prompts'));
      this.promptBlocks.set(blocks);
    } catch {
      this.promptBlocks.set([]);
    } finally {
      this.promptsLoading.set(false);
    }
  }

  protected selectPrompt(block: PromptBlock): void {
    this.selectedPrompt.set(block);
    this.promptPreview.set(null);
  }

  protected async previewPrompt(): Promise<void> {
    this.promptPreviewLoading.set(true);
    try {
      const preview = await firstValueFrom(
        this.http.post<PromptPreview>('/api/admin/prompts/preview', {
          taskName: this.previewTask(),
          stakesLevel: this.previewStakes(),
          format: this.previewFormat(),
        }),
      );
      this.promptPreview.set(preview);
    } catch {
      this.promptPreview.set(null);
    } finally {
      this.promptPreviewLoading.set(false);
    }
  }

  protected promptCategories(): string[] {
    const cats = new Set(this.promptBlocks().map((b) => b.category));
    return [...cats].sort();
  }

  protected promptsByCategory(category: string): PromptBlock[] {
    return this.promptBlocks().filter((b) => b.category === category);
  }

  private async load(): Promise<void> {
    try {
      // AI usage and dashboard stats are bonuses: their failure must not hide the grants and subscribers.
      const [overview, aiUsage, stats] = await Promise.all([
        firstValueFrom(this.http.get<Overview>('/api/admin')),
        firstValueFrom(this.http.get<AiUsage>('/api/admin/ai-usage')).catch(() => null),
        firstValueFrom(this.http.get<DashboardStatsResponse>('/api/admin/stats')).catch(() => null),
      ]);
      this.overview.set(overview);
      this.aiUsage.set(aiUsage);
      this.dashboardStats.set(stats);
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
