import { Routes } from '@angular/router';

import { adminGuard, anonymousOnlyGuard, authenticatedGuard } from './core/auth/guards';
import { Shell } from './core/layout/shell';

// Route titles are translation keys, resolved by TranslatedTitleStrategy.
export const routes: Routes = [
  {
    path: 'sign-in',
    title: 'pages.signIn.title',
    canActivate: [anonymousOnlyGuard],
    loadComponent: () => import('./features/sign-in/sign-in-page').then((m) => m.SignInPage),
  },
  // Reached from account emails (ADR-0013): open whether signed in or not.
  {
    path: 'forgot-password',
    title: 'pages.access.forgot.title',
    loadComponent: () =>
      import('./features/account-access/forgot-password-page').then((m) => m.ForgotPasswordPage),
  },
  {
    path: 'reset-password',
    title: 'pages.access.reset.title',
    data: { purpose: 'reset' },
    loadComponent: () =>
      import('./features/account-access/token-password-page').then((m) => m.TokenPasswordPage),
  },
  {
    path: 'confirm-email',
    title: 'pages.access.confirm.title',
    data: { purpose: 'confirm' },
    loadComponent: () =>
      import('./features/account-access/token-password-page').then((m) => m.TokenPasswordPage),
  },
  {
    path: 'privacy',
    title: 'pages.privacy.title',
    loadComponent: () => import('./features/privacy/privacy-page').then((m) => m.PrivacyPage),
  },
  {
    path: '',
    component: Shell,
    canActivate: [authenticatedGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      {
        path: 'dashboard',
        title: 'nav.dashboard',
        loadComponent: () =>
          import('./features/dashboard/dashboard-page').then((m) => m.DashboardPage),
      },
      {
        path: 'progress',
        title: 'nav.progress',
        loadComponent: () =>
          import('./features/progress/progress-page').then((m) => m.ProgressPage),
      },
      {
        path: 'performance',
        title: 'nav.performance',
        loadComponent: () =>
          import('./features/performance/performance-page').then((m) => m.PerformancePage),
      },
      {
        path: 'tournaments',
        title: 'nav.tournaments',
        loadComponent: () =>
          import('./features/tournaments/tournaments-page').then((m) => m.TournamentsPage),
        // Master-detail: the list stays mounted while the detail changes beside it.
        children: [
          { path: '', children: [] },
          {
            path: ':id',
            loadComponent: () =>
              import('./features/tournaments/tournament-detail').then(
                (m) => m.TournamentDetailPage,
              ),
          },
        ],
      },
      {
        path: 'tournaments/:id/review',
        title: 'pages.tournaments.review.pageTitle',
        loadComponent: () =>
          import('./features/tournaments/tournament-review-page').then(
            (m) => m.TournamentReviewPage,
          ),
      },
      {
        path: 'hands/:id',
        title: 'pages.hand.pageTitle',
        data: { mode: 'page' },
        loadComponent: () =>
          import('./features/hands/hand-replay-page').then((m) => m.HandReplayPage),
      },
      {
        path: 'bankroll',
        title: 'nav.bankroll',
        loadComponent: () =>
          import('./features/bankroll/bankroll-page').then((m) => m.BankrollPage),
      },
      {
        path: 'cash-sessions',
        title: 'nav.cashSessions',
        loadComponent: () =>
          import('./features/cash-sessions/cash-sessions-page').then((m) => m.CashSessionsPage),
        children: [
          { path: '', children: [] },
          {
            path: ':id',
            loadComponent: () =>
              import('./features/cash-sessions/cash-session-detail').then(
                (m) => m.CashSessionDetailPage,
              ),
          },
        ],
      },
      {
        path: 'spin-sessions',
        title: 'nav.spinSessions',
        loadComponent: () =>
          import('./features/spin-sessions/spin-sessions-page').then((m) => m.SpinSessionsPage),
      },
      // The Sessions placeholder became the bankroll (roadmap step 1): keep old links working.
      { path: 'sessions', redirectTo: 'bankroll' },
      {
        path: 'opponents',
        title: 'nav.opponents',
        loadComponent: () =>
          import('./features/opponents/opponents-page').then((m) => m.OpponentsPage),
        children: [
          { path: '', children: [] },
          {
            path: 'hud/:name',
            loadComponent: () =>
              import('./features/opponents/hud-opponent-detail').then(
                (m) => m.HudOpponentDetailPage,
              ),
          },
          {
            path: ':id',
            loadComponent: () =>
              import('./features/opponents/opponent-detail').then((m) => m.OpponentDetailPage),
          },
        ],
      },
      {
        path: 'statistics',
        title: 'nav.statistics',
        loadComponent: () =>
          import('./features/statistics/statistics-page').then((m) => m.StatisticsPage),
      },
      {
        path: 'ranges',
        title: 'nav.ranges',
        loadComponent: () => import('./features/ranges/ranges-page').then((m) => m.RangesPage),
      },
      {
        path: 'training',
        title: 'nav.training',
        loadComponent: () =>
          import('./features/training/training-page').then((m) => m.TrainingPage),
      },
      {
        path: 'training/cbet',
        title: 'nav.cbetDrill',
        loadComponent: () =>
          import('./features/training/cbet-drill-page').then((m) => m.CbetDrillPage),
      },
      {
        path: 'training/postflop',
        title: 'nav.postflopDrill',
        loadComponent: () =>
          import('./features/training/postflop-drill-page').then((m) => m.PostflopDrillPage),
      },
      {
        path: 'leaderboard',
        title: 'nav.leaderboard',
        loadComponent: () =>
          import('./features/leaderboard/leaderboard-page').then((m) => m.LeaderboardPage),
      },
      {
        path: 'achievements',
        title: 'achievements.title',
        loadComponent: () =>
          import('./features/achievements/achievements-page').then((m) => m.AchievementsPage),
      },
      {
        path: 'bookmarks',
        title: 'pages.bookmarks.title',
        loadComponent: () =>
          import('./features/bookmarks/bookmarks-page').then((m) => m.BookmarksPage),
      },
      {
        path: 'leaks',
        title: 'nav.leaks',
        loadComponent: () => import('./features/leaks/leaks-page').then((m) => m.LeaksPage),
      },
      {
        path: 'leaks/references',
        title: 'pages.references.title',
        loadComponent: () =>
          import('./features/leaks/references-page').then((m) => m.ReferencesPage),
      },
      {
        path: 'account',
        title: 'pages.account.title',
        loadComponent: () => import('./features/account/account-page').then((m) => m.AccountPage),
      },
      {
        path: 'coach',
        title: 'pages.coachDashboard.title',
        loadComponent: () =>
          import('./features/coach/coach-dashboard-page').then((m) => m.CoachDashboardPage),
      },
      {
        path: 'coach/:token',
        title: 'pages.coach.title',
        loadComponent: () => import('./features/coach/coach-page').then((m) => m.CoachPage),
      },
      {
        path: 'subscription',
        title: 'pages.subscription.title',
        loadComponent: () =>
          import('./features/subscription/subscription-page').then((m) => m.SubscriptionPage),
      },
      {
        path: 'download',
        title: 'pages.download.title',
        loadComponent: () =>
          import('./features/download/download-page').then((m) => m.DownloadPage),
      },
      {
        path: 'admin',
        title: 'pages.admin.title',
        canActivate: [adminGuard],
        loadComponent: () => import('./features/admin/admin-page').then((m) => m.AdminPage),
      },
      {
        path: 'import',
        title: 'nav.import',
        loadComponent: () => import('./features/import/import-page').then((m) => m.ImportPage),
      },
      {
        path: 'tools/icm',
        title: 'nav.icm',
        loadComponent: () =>
          import('./features/tools/icm-calculator-page').then((m) => m.IcmCalculatorPage),
      },
      {
        path: 'tools/pot-odds',
        title: 'nav.potOdds',
        loadComponent: () => import('./features/tools/pot-odds-page').then((m) => m.PotOddsPage),
      },
      {
        path: 'tools/m-ratio',
        title: 'nav.mRatio',
        loadComponent: () => import('./features/tools/m-ratio-page').then((m) => m.MRatioPage),
      },
      {
        path: 'tools/equity',
        title: 'nav.equity',
        loadComponent: () => import('./features/tools/equity-page').then((m) => m.EquityPage),
      },
      {
        path: 'tools/ev',
        title: 'nav.ev',
        loadComponent: () =>
          import('./features/tools/ev-calculator-page').then((m) => m.EvCalculatorPage),
      },
      {
        path: 'tools/push-fold',
        title: 'nav.pushFold',
        loadComponent: () => import('./features/tools/push-fold-page').then((m) => m.PushFoldPage),
      },
      {
        path: 'tools/bounty',
        title: 'nav.bounty',
        loadComponent: () =>
          import('./features/tools/bounty-calculator-page').then((m) => m.BountyCalculatorPage),
      },
      {
        path: 'tools/bubble-factor',
        title: 'nav.bubbleFactor',
        loadComponent: () =>
          import('./features/tools/bubble-factor-page').then((m) => m.BubbleFactorPage),
      },
      {
        path: 'tools/variance',
        title: 'nav.variance',
        loadComponent: () =>
          import('./features/tools/variance-calculator-page').then((m) => m.VarianceCalculatorPage),
      },
      {
        path: 'tools/cash-variance',
        title: 'nav.cashVariance',
        loadComponent: () =>
          import('./features/tools/cash-variance-calculator-page').then(
            (m) => m.CashVarianceCalculatorPage,
          ),
      },
      {
        path: '**',
        title: 'pages.notFound.title',
        loadComponent: () =>
          import('./features/not-found/not-found-page').then((m) => m.NotFoundPage),
      },
    ],
  },
];
