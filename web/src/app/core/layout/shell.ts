import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import {
  Eye,
  EyeOff,
  History,
  Menu,
  Volume2,
  VolumeOff,
  Moon,
  PanelLeftClose,
  PanelLeftOpen,
  Sparkles,
  Sun,
  X,
} from 'lucide';
import { filter, map } from 'rxjs';

import { Button } from '../../shared/ui/button/button';
import { BrandMark } from '../../shared/ui/brand-mark/brand-mark';
import { GameTypeToggle } from '../../shared/ui/game-type-toggle/game-type-toggle';
import { Icon } from '../../shared/ui/icon/icon';
import { SessionService } from '../auth/session.service';
import { BillingService } from '../billing/billing.service';
import { WelcomeService } from '../auth/welcome';
import { GhostModeService } from '../ghost-mode/ghost-mode.service';
import { LanguageSelect } from '../i18n/language-select';
import {
  ADMIN_NAVIGATION,
  CHEVRON_DOWN,
  NavigationItem,
  NavigationSection,
  PRIMARY_NAVIGATION,
  SECONDARY_NAVIGATION,
} from '../navigation/navigation';
import { AudioService } from '../audio/audio.service';
import { LocalPreferenceStore } from '../storage/local-preference-store';
import { ThemeService } from '../theme/theme.service';
import { GameTypeService } from '../game-type/game-type.service';
import { GameType } from '../../features/statistics/statistics-api';
import { OnboardingChecklist } from '../../shared/ui/onboarding-checklist/onboarding-checklist';
import { Feature, MINIMUM_PLAN } from '../billing/billing.service';
import { OnboardingService } from '../onboarding/onboarding.service';
import { BannerService } from '../banners/banner.service';
import { BannerBar } from '../../shared/ui/banner-bar/banner-bar';
import { AchievementToast } from '../../shared/ui/achievement-toast/achievement-toast';
import { CommandPalette, PaletteEntry } from '../../shared/ui/command-palette/command-palette';
import { ShortcutHelp } from '../../shared/ui/shortcut-help/shortcut-help';
import { WelcomeIntro } from './welcome-intro';

const SIDEBAR_STORAGE_KEY = 'sidebar-collapsed';

/** Two-key chord targets: press G then the letter to navigate. */
const GO_SHORTCUTS: Record<string, string> = {
  d: '/dashboard',
  s: '/statistics',
  l: '/leaks',
  t: '/tournaments',
  r: '/ranges',
  i: '/import',
  o: '/opponents',
  p: '/progress',
  b: '/bankroll',
  k: '/training',
};

/** Pages whose figures a Starter account sees over its history window only (ADR-0014). */
const WINDOWED_PAGES = ['/statistics', '/leaks', '/ranges', '/tournaments', '/performance'];

@Component({
  selector: 'app-shell',
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    TranslocoDirective,
    Icon,
    Button,
    BrandMark,
    GameTypeToggle,
    LanguageSelect,
    OnboardingChecklist,
    WelcomeIntro,
    BannerBar,
    AchievementToast,
    CommandPalette,
    ShortcutHelp,
  ],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:keydown.escape)': 'closeMobileNavigation()',
    '(document:keydown)': 'onDocKeydown($event)',
  },
})
export class Shell {
  private readonly store = inject(LocalPreferenceStore);
  private readonly document = inject(DOCUMENT);
  private readonly http = inject(HttpClient);
  protected readonly theme = inject(ThemeService);
  protected readonly audio = inject(AudioService);
  protected readonly ghost = inject(GhostModeService);
  protected readonly gameTypeService = inject(GameTypeService);
  protected readonly session = inject(SessionService);
  protected readonly onboarding = inject(OnboardingService);
  private readonly bannerService = inject(BannerService);
  private readonly router = inject(Router);

  protected readonly primaryNavigation = computed(() =>
    filterNavigation(PRIMARY_NAVIGATION, this.gameTypeService.current()),
  );
  protected readonly secondaryNavigation = computed(() =>
    this.session.user()?.isAdmin
      ? [...SECONDARY_NAVIGATION, ADMIN_NAVIGATION]
      : SECONDARY_NAVIGATION,
  );
  protected readonly billing = inject(BillingService);
  protected readonly icons = {
    ChevronDown: CHEVRON_DOWN,
    Eye,
    EyeOff,
    History,
    Menu,
    Moon,
    PanelLeftClose,
    PanelLeftOpen,
    Sparkles,
    Sun,
    Volume2,
    VolumeOff,
    X,
  };

  protected readonly shortcutHelpOpen = signal(false);
  /** Two-key chord: after pressing G, the next letter navigates. Resets after 800 ms. */
  private gPending = false;
  private gTimer: ReturnType<typeof setTimeout> | undefined;

  private readonly expandedGroups = signal<ReadonlySet<string>>(new Set());
  private readonly collapsedGroups = signal<ReadonlySet<string>>(new Set());

  private readonly url = toSignal(
    inject(Router).events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
    ),
    { initialValue: inject(Router).url },
  );

  /** A Starter account on a page limited to recent history: say so, and that nothing is lost. */
  protected readonly windowed = computed(
    () =>
      this.billing.isStarter() &&
      WINDOWED_PAGES.some((page) => this.url().split('?')[0].startsWith(page)),
  );

  /** Total AI credits remaining: monthly allowance not yet used + purchased top-up balance. */
  protected readonly creditsLeft = computed(() => {
    const s = this.billing.summary();
    if (!s) return null;
    return Math.max(0, s.monthlyCredits - s.creditsUsedThisMonth) + s.purchasedCreditsBalance;
  });

  /** Percentage of monthly credits still available (the bar fill). */
  protected readonly creditBarPercent = computed(() => {
    const s = this.billing.summary();
    if (!s || s.monthlyCredits === 0) return 100;
    return Math.round(
      (Math.max(0, s.monthlyCredits - s.creditsUsedThisMonth) / s.monthlyCredits) * 100,
    );
  });

  /** Visual state: matches the topbar thresholds (≤ 5 = low, 0 = empty). */
  protected readonly creditLevel = computed<'normal' | 'low' | 'empty'>(() => {
    const left = this.creditsLeft();
    if (left === null) return 'normal';
    if (left === 0) return 'empty';
    if (left <= 5) return 'low';
    return 'normal';
  });

  /** Command palette (⌘K / Ctrl+K). */
  protected readonly paletteOpen = signal(false);

  /** Flattened navigation entries for the command palette. */
  protected readonly paletteEntries = computed<readonly PaletteEntry[]>(() => {
    const entries: PaletteEntry[] = [];
    for (const section of this.primaryNavigation()) {
      for (const item of section.items) {
        if (item.children) {
          for (const child of item.children) {
            entries.push({
              path: child.path,
              labelKey: child.labelKey,
              icon: child.icon,
              sectionKey: section.labelKey ?? undefined,
            });
          }
        } else {
          entries.push({
            path: item.path,
            labelKey: item.labelKey,
            icon: item.icon,
            sectionKey: section.labelKey ?? undefined,
          });
        }
      }
    }
    for (const item of this.secondaryNavigation()) {
      entries.push({ path: item.path, labelKey: item.labelKey, icon: item.icon });
    }
    return entries;
  });

  /** Desktop only: tablets always use the compact rail, phones the off-canvas drawer (see shell.scss). */
  protected readonly collapsed = signal(this.store.read(SIDEBAR_STORAGE_KEY) === 'true');
  protected readonly mobileNavigationOpen = signal(false);
  /** Once, right after signing in from this tab. */
  protected readonly welcome = signal(inject(WelcomeService).consume());
  protected readonly firstName = computed(
    () => this.session.user()?.displayName.trim().split(/\s+/)[0] ?? '',
  );
  protected readonly initials = computed(() => {
    const name = this.session.user()?.displayName ?? '';
    const parts = name.trim().split(/\s+/);
    if (parts.length >= 2) return (parts[0][0] + parts[1][0]).toUpperCase();
    return name.substring(0, 2).toUpperCase();
  });

  constructor() {
    void this.billing.load();
    void this.bannerService.load();

    effect(() => {
      const requiredType = resolveRequiredGameType(this.url());
      if (requiredType && requiredType !== this.gameTypeService.current()) {
        this.gameTypeService.set(requiredType);
      }
    });

    // Auto-complete URL-based onboarding steps on navigation.
    effect(() => {
      const path = this.url().split('?')[0];
      if (path.startsWith('/leaks')) void this.onboarding.complete('viewLeaks');
      if (path.startsWith('/opponents')) void this.onboarding.complete('checkOpponent');
    });
  }

  protected isGroupExpanded(item: NavigationItem): boolean {
    if (this.collapsedGroups().has(item.path)) return false;
    return (
      this.expandedGroups().has(item.path) ||
      !!item.children?.some((child) => this.url().split('?')[0].startsWith(child.path))
    );
  }

  protected toggleGroup(item: NavigationItem): void {
    const isOpen = this.isGroupExpanded(item);
    if (isOpen) {
      this.collapsedGroups.update((set) => new Set(set).add(item.path));
      this.expandedGroups.update((set) => {
        const next = new Set(set);
        next.delete(item.path);
        return next;
      });
    } else {
      this.collapsedGroups.update((set) => {
        const next = new Set(set);
        next.delete(item.path);
        return next;
      });
      this.expandedGroups.update((set) => new Set(set).add(item.path));
    }
  }

  protected toggleCollapsed(): void {
    this.collapsed.update((value) => !value);
    this.store.write(SIDEBAR_STORAGE_KEY, String(this.collapsed()));
  }

  protected openMobileNavigation(): void {
    this.mobileNavigationOpen.set(true);
  }

  protected closeMobileNavigation(): void {
    this.mobileNavigationOpen.set(false);
  }

  protected toggleTheme(event: MouseEvent): void {
    // Circular reveal from the click point using View Transitions API when available.
    // Falls back to an instant switch on browsers without the API or under reduced-motion.
    const reduced =
      this.document.defaultView?.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? true;
    if (reduced || !('startViewTransition' in this.document)) {
      this.theme.toggle();
      return;
    }

    const x = event.clientX;
    const y = event.clientY;
    const radius = Math.hypot(
      Math.max(x, this.document.documentElement.clientWidth - x),
      Math.max(y, this.document.documentElement.clientHeight - y),
    );

    const transition = (
      this.document as Document & {
        startViewTransition: (cb: () => void) => { ready: Promise<void> };
      }
    ).startViewTransition(() => {
      this.theme.toggle();
    });

    transition.ready.then(() => {
      this.document.documentElement.animate(
        {
          clipPath: [`circle(0px at ${x}px ${y}px)`, `circle(${radius}px at ${x}px ${y}px)`],
        },
        {
          duration: 500,
          easing: 'cubic-bezier(0.16, 1, 0.3, 1)',
          pseudoElement: '::view-transition-new(root)',
        },
      );
    });
  }

  protected onDocKeydown(event: KeyboardEvent): void {
    // Ignore when typing in an input, textarea or contenteditable.
    const tag = (event.target as HTMLElement).tagName;
    const editable = (event.target as HTMLElement).isContentEditable;
    const isInput = tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || editable;

    // ⌘K / Ctrl+K: command palette (always, even in inputs).
    if ((event.metaKey || event.ctrlKey) && event.key === 'k') {
      event.preventDefault();
      this.paletteOpen.update((v) => !v);
      return;
    }

    // All other shortcuts are disabled when typing or when a modal is open.
    if (isInput || this.paletteOpen() || this.shortcutHelpOpen()) return;

    // "?" shows the shortcut help dialog.
    if (event.key === '?' || (event.shiftKey && event.key === '/')) {
      event.preventDefault();
      this.shortcutHelpOpen.set(true);
      return;
    }

    // Two-key chord: G → <letter> navigates to a page.
    if (this.gPending) {
      this.gPending = false;
      clearTimeout(this.gTimer);
      const dest = GO_SHORTCUTS[event.key.toLowerCase()];
      if (dest) {
        event.preventDefault();
        void this.router.navigate([dest]);
      }
      return;
    }
    if (event.key === 'g' && !event.metaKey && !event.ctrlKey && !event.altKey) {
      this.gPending = true;
      this.gTimer = setTimeout(() => (this.gPending = false), 800);
    }
  }

  protected paletteNavigate(path: string): void {
    this.paletteOpen.set(false);
    this.closeMobileNavigation();
    void this.router.navigate([path]);
  }

  protected switchGameType(type: GameType): void {
    if (type === this.gameTypeService.current()) return;
    this.gameTypeService.set(type);
    void this.router.navigate(['/dashboard']);
  }

  protected signOut(): void {
    void this.session.signOut();
  }

  protected skipToContent(): void {
    this.document.getElementById('main-content')?.focus();
  }

  protected async stopImpersonation(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/api/admin/impersonate/stop', {}));
    } finally {
      this.document.location.assign('/admin');
    }
  }

  /** Returns the minimum plan name (e.g. "Pro") when the item is locked, null otherwise. */
  protected featureBadge(feature: Feature | undefined): string | null {
    if (!feature) return null;
    if (this.billing.allows(feature)) return null;
    const plan = MINIMUM_PLAN[feature];
    return plan.charAt(0).toUpperCase() + plan.slice(1);
  }
}

function resolveRequiredGameType(url: string): GameType | undefined {
  const path = url.split('?')[0];
  for (const section of PRIMARY_NAVIGATION) {
    for (const item of section.items) {
      if (item.visibleFor && path.startsWith(item.path)) return item.visibleFor;
      if (item.children) {
        for (const child of item.children) {
          if (child.visibleFor && path.startsWith(child.path)) return child.visibleFor;
        }
      }
    }
  }
  return undefined;
}

function filterNavigation(
  sections: readonly NavigationSection[],
  gameType: string,
): readonly NavigationSection[] {
  return sections
    .map((section) => {
      const items = section.items
        .filter((item) => !item.visibleFor || item.visibleFor === gameType)
        .map((item) =>
          item.children
            ? {
                ...item,
                children: item.children.filter(
                  (child) => !child.visibleFor || child.visibleFor === gameType,
                ),
              }
            : item,
        );
      return { ...section, items };
    })
    .filter((section) => section.items.length > 0);
}
