# Changelog

## [Non publié]

### Correctifs

- **web**: Add missing player-card and achievements-widget files
- **web**: Show tournaments count instead of hands in tournament mode
- **web**: SEO audit fixes — sitemap, titles, descriptions, headings, links

### Fonctionnalités

- **web**: Add shimmer border and pulse animation to coach explanation button
- **web**: Harmonize visual design and i18n across all pages

### Maintenance

- **web**: Update hud-latest.json to v0.10.9
- **web**: Hide HUD download section until public release

## [hud-v0.10.9] — 2026-12-02

### Fonctionnalités

- **web**: Add supported rooms strip to landing page
- **hud**: Add Apple code signing and notarization

### Maintenance

- **hud**: Bump version to 0.10.9

## [2026.11.30-22acb61] — 2026-11-30

### Correctifs

- **web**: Align i18n keys with camelCase enum serialization in drill pages

## [2026.11.29-1727938] — 2026-11-29

### Fonctionnalités

- **domain,web**: Mixed spot indicator for borderline opening drill hands

## [2026.11.29-fd6779c] — 2026-11-29

### Correctifs

- **api**: Sequentialize achievement snapshot queries to prevent DbContext concurrency

## [2026.11.29-e53340f] — 2026-11-29

### Correctifs

- **api**: Replace heavy TournamentDetailService with lightweight format query in ScoutingService
- **web**: Fix leaderboard accuracy column misalignment

### Fonctionnalités

- **api,web**: Retroactive achievement evaluation via backend snapshot
- **web**: Add comparison section to landing page (FR/EN/ES)
- **api,web**: Marketing optimizations + live hands counter
- **web**: Scroll-reveal animations, hero entrance on desktop, gold glow CTA
- **web**: Card flip, typing effect, parallax and hover lift animations

## [2026.11.27-87945e6] — 2026-11-27

### Correctifs

- **api**: Increase command timeout for backfill queries and add worker backoff
- **web**: Expand skill radar viewBox to prevent label clipping
- **web**: Fix leaderboard accuracy column misalignment on highlighted row
- **web**: Remove unused imports flagged by lint
- **web**: Add missing allInEquity to replay spec fixture

### Fonctionnalités

- **web**: Add list-stagger and badge-pop animations
- **web**: Add confetti, dark mode circular reveal and sound effects
- **web**: Add skill radar chart and debrief reveal animations
- **web**: Add achievements system with badges, toast and dedicated page
- **web**: Add replayer animations — card shimmer, pot pulse, all-in flash, winner burst and sounds
- **web**: Add session highlights strip for key moments
- **web,api**: Add equity visualizer bar in hand replayer
- **web,api**: Add scouting report — opponents and table composition per tournament

### Maintenance

- Remove accidentally committed screenshot

## [2026.11.25-cdfe5b5] — 2026-11-25

### Correctifs

- **web**: Keep AI commentary in left column beside action log
- **api**: Reinforce language instruction in hand commentary prompt

## [2026.11.25-38e7ffe] — 2026-11-25

### Tests

- **web**: Add 18 E2E tests for bookmarks enrichment, cash session detail and hand commentary Q&A

## [2026.11.25-0c17a5e] — 2026-11-25

### Correctifs

- **web**: Repair 33 pre-existing E2E failures across 6 test files
- **web**: Defensive guards and drawer SCSS extraction
- **web**: Remove leaked config key from admin AI usage description
- **web**: Resolve 8 angular-eslint a11y errors
- **web**: Add 5 missing i18n keys in es.json

### Documentation

- Update CHANGELOG and README for 2026-11-25 release

### Fonctionnalités

- **coaching**: Streaming SSE Q&A with persistent coaching memory
- **web**: Reduced motion, credit gauge, reliability badges, command palette
- **web**: Keyboard shortcuts, stat tile sparklines, shortcut help dialog
- **web,api**: Hand bookmarks with toggle, list page and E2E tests
- **web,api**: Bookmark enrichment with inline notes and tags
- **web**: Coaching Q&A on hand replay, debrief and drawer on cash detail
- **web,api**: Bookmark export with CSV download and clipboard copy

### Maintenance

- Add Claude agents and skill commands for dev workflow
- Gitignore .codex/ (duplicate agent definitions)

## [2026.11.19-4d4be29] — 2026-11-19

### Performance

- **infra**: Add IMemoryCache to SubscriptionStore, LeaderboardStore and FeatureFlagStore

## [2026.11.18-4cece55] — 2026-11-18

### Fonctionnalités

- **api**: Increase Starter plan from 3 to 5 monthly credits

### Maintenance

- Update all references from 3 to 5 Starter credits

## [2026.11.18-b96cb69] — 2026-11-18

### Correctifs

- **ci**: Add checkout step before paths-filter
- **ci**: Add contents:read permission to changes job

### Fonctionnalités

- **api,web**: Weekly AI summary email with opt-out toggle

### Maintenance

- Codex agents, ci workflow and admin page pending changes

## [2026.11.18-1eeff7d] — 2026-11-18

### Correctifs

- **web**: Align credit adjustment form fields in admin panel

## [2026.11.17-e869e55] — 2026-11-17

### Correctifs

- **site**: Replace specific AI model name in blog comparison table

## [2026.11.17-2683c62] — 2026-11-17

### Fonctionnalités

- **site**: Web manifest, RSS feed, preconnect, AI crawl block, 2 ES blog articles

## [2026.11.17-1774a94] — 2026-11-17

### Fonctionnalités

- **site**: EN/ES blog, glass comparison table, JSON-LD blog build, hreflang i18n

## [2026.11.17-1c5d14a] — 2026-11-17

### Fonctionnalités

- **site**: PokerStars banner, 2 blog articles, EN blog, 12 ES tool guides, i18n 404

## [2026.11.17-c78c503] — 2026-11-17

### Correctifs

- **site**: Plan UTM on pricing CTAs, demo CTA slide, partners footer links

## [2026.11.17-03d1936] — 2026-11-17

### Correctifs

- **site**: SEO quick wins — 404 page, og:url, WebP demo, cache screenshots, GDPR fonts
- **site**: SEO quick wins — image dimensions, blog schema, cross-links, sitemap

### Fonctionnalités

- **site**: Add EN translations for 12 tool guide pages with hreflang & sitemap

## [2026.11.16-aadd89a] — 2026-11-16

### Fonctionnalités

- **hand-histories**: Add PokerStars tournament hand history parser
- **web**: Announce PokerStars MTT & Spin support

### Maintenance

- **site**: Update EN, ES, partners & blog for PokerStars availability

## [2026.11.16-41fccef] — 2026-11-16

### Correctifs

- **domain**: Eliminate classification gap for moderate-VPIP passive players

## [2026.11.16-fc8574b] — 2026-11-16

### Correctifs

- **infra**: Enable Npgsql retry on transient failures

## [2026.11.16-4019647] — 2026-11-16

### Correctifs

- **api,web**: Serialize admin enums as camelCase for i18n keys
- **web**: Nest inputs in labels for a11y lint compliance

### Fonctionnalités

- **api,web**: Add admin user management, credit adjustments and audit log
- **api,web**: Add admin Phase 2 — dashboard stats, feature flags, impersonation
- **api,web**: Add admin Phase 3 — broadcast banners, data export, AI prompt viewer

### Maintenance

- Add Codex agent definitions and AGENTS.md

## [2026.11.15-03cfe98] — 2026-11-15

### Fonctionnalités

- **web**: Add Pro plan badges on ranges and training nav items

## [2026.11.15-711d95d] — 2026-11-15

### Correctifs

- **web**: Gate HUD download behind Pro plan

## [2026.11.15-c50ee2f] — 2026-11-15

### Fonctionnalités

- **web,api**: Add interactive onboarding checklist

## [2026.11.15-749a347] — 2026-11-15

### Correctifs

- **web**: Use strict equality for trendPp null check (lint)

### Fonctionnalités

- **web,api**: Add trend indicator on leak cards

## [2026.11.15-449cfa2] — 2026-11-15

### Correctifs

- **domain**: Widen CallingStationPfrMax for full-ring classification
- **domain**: Align CallingStationPfrMax with ManiacPfr across all formats

## [2026.11.15-707cf11] — 2026-11-15

### Correctifs

- **web**: Add missing i18n keys to es.json

### Fonctionnalités

- **web,api**: Add tilt tracker to tournament detail page
- **web,api**: Add tilt tracker to spin sessions
- **api**: Qualify HUD opponent stats by room
- **web,api**: Add buy-in and table-size filters to spin sessions

## [2026.11.15-6919845] — 2026-11-15

### Correctifs

- **api**: Resolve N+1 queries in CoachDashboard and TournamentReview

## [2026.11.15-ff06297] — 2026-11-15

### Correctifs

- **domain**: Widen LAG gap threshold to reduce false Unknown classifications

### Fonctionnalités

- **api**: Enrich hand commentary context with BB defence, Nash call and all-in equity
- **web**: Hide commentary generate button on trivial hands (fold preflop, walk)
- **api**: Inject c-bet and vs 3-bet references into hand commentary context
- **api**: Inject multiway pot and SPR into hand commentary context

## [2026.11.15-1798e7a] — 2026-11-14

### Correctifs

- **web**: Pass selected language to hand commentary API calls

## [2026.11.14-781b99c] — 2026-11-14

### Correctifs

- **web**: Restore hand replay drawer layout broken by commentary grid placement
- **web**: Make hand replay drawer scrollable when commentary overflows

## [2026.11.14-5903945] — 2026-11-14

### Correctifs

- **api**: Serialize drill enums as camelCase in spot responses

## [2026.11.14-b3b21e9] — 2026-11-14

### Correctifs

- **web**: Use Record type for HeatmapData to satisfy eslint

### Fonctionnalités

- **api,web**: Real spots for c-bet and barrel drills
- **api,web**: Interactive coaching Q&A on all report panels
- **api,web**: Anonymous training leaderboard with composite scoring
- **api,web**: Range vs range equity heatmap visualizer

## [2026.11.14-c641f03] — 2026-11-14

### Fonctionnalités

- **api,web**: Postflop barrel drill — turn and river barrel decisions

## [2026.11.14-52999e2] — 2026-11-14

### Fonctionnalités

- **api,web**: Postflop sizing leak detection for c-bet sizing

## [2026.11.14-4fc5395] — 2026-11-14

### Fonctionnalités

- **api,web**: Session tilt tracker for cash game sessions

## [2026.11.14-c23ec90] — 2026-11-14

### Fonctionnalités

- **api,web**: On-demand AI hand commentary for any hand

## [2026.11.14-da924ce] — 2026-11-14

### Correctifs

- **web**: Add badge and legend i18n keys to es.json

### Fonctionnalités

- **domain,web**: Short-stack defence ranges, cash HU sizing fix, compact badges

## [2026.11.14-cb0437c] — 2026-11-14

### Maintenance

- Add Claude Code project structure — agents, rules, commands

## [2026.11.14-8d6c64c] — 2026-11-14

### Correctifs

- **web**: Fix drawer position:fixed broken by page-enter animation

## [2026.11.14-11a8922] — 2026-11-14

### Correctifs

- **web**: Center replay in drawer — fixed-height flex layout

## [2026.11.14-ede445d] — 2026-11-14

### Correctifs

- **web**: Center hand replay vertically on screen

## [2026.11.14-f0c6813] — 2026-11-14

### Correctifs

- **web**: Keep two-column layout in replay drawer (log on right)

## [2026.11.14-9810f45] — 2026-11-14

### Correctifs

- **ci**: Sync deploy scripts to server before deploying
- **ci**: Replace scp-action with native scp/ssh for deploy sync
- **web**: Make hand replay responsive on small screens
- **ci**: Use ssh-action with base64-encoded scripts instead of scp

## [2026.11.14-3f3d508] — 2026-11-14

### Fonctionnalités

- **web**: Open hand replay in a slide-in drawer on tournament detail

### Maintenance

- **web**: Raise anyComponentStyle budget to 12kB warning / 16kB error

## [2026.11.13-6cb00fb] — 2026-11-13

### Correctifs

- **deps**: Override minimatch to 11.0.1 to resolve CVE (GHSA-g3hv-75wg-m249)

## [2026.11.13-5cba2a4] — 2026-11-13

### Correctifs

- **coaching**: Add explicit suited/offsuit label to AI hand narratives

## [2026.11.12-da18ee4] — 2026-11-12

### Documentation

- **partners**: Add club & association partner kit page

## [2026.11.12-e078b05] — 2026-11-12

### Maintenance

- **web**: Update hud-latest.json to v0.10.7
- **web**: Update hud-latest.json to v0.10.8

## [hud-v0.10.8] — 2026-11-11

### Maintenance

- **hud**: Point updater to nutsiq-hud-releases + install:local script

## [hud-v0.10.7] — 2026-11-11

### Fonctionnalités

- **hud**: Fix phantom session on restart + admin log viewer

## [2026.11.11-9db17b4] — 2026-11-11

### Maintenance

- **web**: Update hud-latest.json to v0.10.6

## [hud-v0.10.6] — 2026-11-11

### Fonctionnalités

- **hud**: Resilient window detection and non-blocking permission flow

### Maintenance

- **hud**: Bump version to 0.10.6

## [2026.11.11-7741f8d] — 2026-11-11

### Maintenance

- **web**: Update hud-latest.json to v0.10.0

## [hud-v0.10.0] — 2026-11-11

### Fonctionnalités

- **hud**: V0.10.0 — topbar settings, card reorg, hero session, responsive

## [2026.11.10-1709d3e] — 2026-11-10

### Fonctionnalités

- **site**: Add WELCOME10 promo banner on pricing section (FR/EN/ES)

## [2026.11.10-608f8e8] — 2026-11-10

### Performance

- Cache and optimize CountPendingAsync / CountPendingCashAsync queries

## [2026.11.10-d19e3fe] — 2026-11-10

### Correctifs

- Use IDbContextFactory in ReferenceOverrideStore to prevent concurrent DbContext access

## [2026.11.10-95a87b9] — 2026-11-10

### Maintenance

- **web**: Update hud-latest.json to v0.9.1

## [hud-v0.9.1] — 2026-11-10

### Correctifs

- Audit P1-P3 — SQL filter Spin debriefs, AI rate limiting, fire-and-forget safety
- Audit P1/P5/P6 — CSRF antiforgery, parallel phase strategy, bounded stats cache
- Audit P1/P2 HUD — WebSocket origin validation, DateTimeOffset InvariantCulture
- Audit P5-P7 — CSRF antiforgery, Busiest tie-break, auth test coverage

### Maintenance

- **hud**: Bump version to 0.9.1

## [2026.11.09-5de8cb5] — 2026-11-09

### Maintenance

- **web**: Update hud-latest.json to v0.9.0

## [hud-v0.9.0] — 2026-11-09

### Fonctionnalités

- **hud**: Lot 1 — Dashboard experience enhancements
- **hud**: Lot 2 — Coaching & performance enhancements
- **hud**: Lot 3 — ES modules, enriched tests & performance marks

### Maintenance

- **hud**: Bump version to 0.9.0

## [2026.11.09-36cbf8e] — 2026-11-09

### Fonctionnalités

- **ranges**: HU/3-max range expansion — stakes-aware opens, defence, vs-3-bet, sizing, drills
- **ranges**: Add FR push-fold positions (UTG, UTG1, UTG2) to free tool
- **coaching**: HU limp/raise strategy reference and debrief integration
- **ranges**: Asymmetric stacks push/fold solver (ADR-0023)
- **coaching**: Integrate asymmetric push/fold into debriefs

### Maintenance

- **web**: Fix lint errors — remove unused imports and stale eslint-disable

## [hud-v0.8.1] — 2026-11-09

### Correctifs

- **hud**: Phase D — empty state, quit hang fix, confidence badge companion

### Fonctionnalités

- **hud**: Unify classification with backend and add confidence/format context
- **hud**: Phase C — confidence UI, StatsStore migration, extended stats tests, overlay popup
- **coaching**: Propagate stakes level in cash debrief and add cash-aware classification
- **coaching**: Add CashShortHanded classification thresholds for HU/3-max cash

### Maintenance

- **hud**: Bump version to 0.8.1

## [2026.11.09-92e13ff] — 2026-11-09

### Correctifs

- **hud**: Validate sample size on HUD AI endpoints and add auth test coverage
- **opponents**: Pass distinct tournament count instead of always zero

### Fonctionnalités

- **opponents**: Add classification confidence level based on sample size

### Tests

- **coaching**: Add 21 cross-format validation tests for AI fact builders

## [2026.11.09-15d20d7] — 2026-11-09

### Fonctionnalités

- **coaching**: Enrich all AI tasks with strategic data and fix remaining routing

## [2026.11.09-b99c600] — 2026-11-09

### Fonctionnalités

- **coaching**: Fix context routing and inject strategic references into debriefs

## [2026.11.09-805e7b9] — 2026-11-09

### Maintenance

- **ci**: Set 1-day retention on HUD release artifacts

## [2026.11.08-1fec818] — 2026-11-08

### Correctifs

- Merge opponent stats across poker accounts in GetByUserAsync

## [2026.11.08-27f11ee] — 2026-11-08

### Performance

- Add partial index for entry-attribution backfill query

## [2026.11.08-5b2cb76] — 2026-11-08

### Maintenance

- **web**: Update hud-latest.json to v0.8.0

## [hud-v0.8.0] — 2026-11-08

### Fonctionnalités

- **hud**: Quick ranges, push/fold Nash, table tabs, layout split

### Maintenance

- **web**: Update hud-latest.json to v0.7.9

## [2026.11.08-1541f44] — 2026-11-08

### Fonctionnalités

- Format-aware coaching, leak context, hand replay drawer & fixes

## [2026.11.07-10ba8f8] — 2026-11-07

### Fonctionnalités

- **hud**: Unified dashboard, responsive companion, lobby filter, alwaysOnTop fix

### Maintenance

- **web**: Update hud-latest.json to v0.7.4
- **web**: Update hud-latest.json to v0.7.5
- **web**: Update hud-latest.json to v0.7.7
- **web**: Update hud-latest.json to v0.7.8

## [hud-v0.7.8] — 2026-11-07

### Fonctionnalités

- **hud**: Add companion dashboard with charts and coach

## [hud-v0.7.7] — 2026-11-07

### Correctifs

- **hud**: Remove tight isOnScreen filter that rejected valid AX windows
- **hud**: Normalize AX titles + add 9-max seat positions

### Maintenance

- **hud**: Bump version to 0.7.6
- **hud**: Bump version to 0.7.7

## [hud-v0.7.5] — 2026-11-07

### Maintenance

- **hud**: Bump version to 0.7.5

### Tests

- **hud**: Add Playwright overlay matching tests for multi-table

## [hud-v0.7.4] — 2026-11-07

### Correctifs

- **hud**: AX-first window detection + remove companion tabs

### Maintenance

- **hud**: Bump version to 0.7.4

## [2026.11.07-f01c310] — 2026-11-07

### Maintenance

- **web**: Update hud-latest.json to v0.7.2
- **web**: Update hud-latest.json to v0.7.3

## [hud-v0.7.3] — 2026-11-07

### Correctifs

- **hud**: Prevent overlay swap between tables with similar names

### Maintenance

- **hud**: Bump version to 0.7.3

## [hud-v0.7.2] — 2026-11-07

### Correctifs

- **hud**: Prevent click-saves-position bug and make overlay responsive

### Maintenance

- **hud**: Bump version to 0.7.2

## [2026.11.07-99b1322] — 2026-11-07

### Correctifs

- **leaks**: Replace <dialog> with div overlay for reliable drawer animation
- **leaks**: Replace routerLink with href to prevent navigation on drawer open
- **leaks**: Use @keyframes for drawer slide-in to guarantee animation
- **coverage**: Scope raw SQL command to prevent NpgsqlOperationInProgressException

### Performance

- **coverage**: Replace LINQ with CTE for stale tournament detection

## [2026.11.07-f2b7f6b] — 2026-11-07

### Correctifs

- **leaks**: Use Web Animations API for drawer slide-in/out

## [2026.11.07-cb796dc] — 2026-11-07

### Correctifs

- **leaks**: Use @starting-style for drawer slide-in animation
- **leaks**: JS-driven drawer slide animation for cross-browser support
- **leaks**: Force reflow before drawer slide-in for reliable animation

## [2026.11.07-e59a3b6] — 2026-11-07

### Fonctionnalités

- **leaks**: Hand replay drawer for fluid navigation from coach examples

## [2026.11.07-e4caecd] — 2026-11-07

### Correctifs

- **web**: Add missing cbetRiver and foldToCbetRiver to LeakStat type

### Fonctionnalités

- **leaks**: Open example hands in new tab and cache coach panels across navigation

## [2026.11.07-ef88633] — 2026-11-07

### Fonctionnalités

- **coaching**: Dynamic language for HUD prompts, game-type-aware context for monthly report

### Refactoring

- **coaching**: Optimize AI prompts — programmatic term replacement, compiled regex, debrief consolidation

## [2026.11.07-1ab6e45] — 2026-11-07

### Performance

- **infra**: Fast-path count check in GetPendingAsync to avoid full scan

## [2026.11.07-b0a8323] — 2026-11-07

### Performance

- **infra**: Replace LEFT JOIN anti-pattern in GetPendingAsync

## [2026.11.07-c7edaa8] — 2026-11-07

### Correctifs

- **web**: Add missing RouterLink import to Spin sessions page

## [2026.11.07-01568a0] — 2026-11-07

### Correctifs

- **web**: Move customize references link into leaks toolbar
- **infra**: Recompute per-opponent predominant_max_seats for mixed-format accounts
- **api**: Replace untranslatable FormatMatches with SQL-safe seat range
- **web**: Remove unused AnimatedNumber and Spotlight imports

### Fonctionnalités

- **domain**: Stakes-differentiated reference ranges for 3-max and HU
- **api**: Aggregate Spin performance KPIs with multiplier breakdown
- **leaks**: ICM pressure context in leak analysis and Spin debrief
- **web**: ICM badge on leaks page and Spin performance KPI panel

## [2026.11.07-1ee3143] — 2026-11-07

### Correctifs

- **api**: Case-insensitive enum binding for reference endpoints

## [2026.11.07-1f92531] — 2026-11-07

### Fonctionnalités

- **leaks,api**: Format-aware reference overrides, expose missing stats
- **web**: Format-aware references page with toggle

### Maintenance

- **web**: Update hud-latest.json to v0.7.1

## [2026.11.06-8c5e9a9] — 2026-11-06

### Fonctionnalités

- **domain,infra**: Format-aware classification in backend via predominant_max_seats
- **hud,api**: Propagate predominantMaxSeats through HUD sync pipeline

### Maintenance

- **web**: Update hud-latest.json to v0.5.0

## [2026.11.06-42e6748] — 2026-11-06

### Maintenance

- **web**: Update hud-latest.json to v0.6.2
- **web**: Update hud-latest.json to v0.6.3
- **web**: Update hud-latest.json to v0.6.4
- **web**: Update hud-latest.json to v0.6.5
- **web**: Update hud-latest.json to v0.7.0

## [hud-v0.7.1] — 2026-11-06

### Fonctionnalités

- **hud**: Format-aware player classification in companion app

### Maintenance

- **hud**: Bump version to 0.7.1

## [hud-v0.7.0] — 2026-11-06

### Correctifs

- **domain**: Fix player classification thresholds for Maniac and CallingStation

### Fonctionnalités

- **domain,hud**: Format-aware player classification (Spin/3-max thresholds)
- **domain,hud**: Add full ring classification thresholds

### Maintenance

- **hud**: Bump version to 0.7.0

## [hud-v0.6.5] — 2026-11-06

### Correctifs

- **hud**: Assign distinct table per overlay via tableIndex fallback
- **hud**: Show explicit dialog for Accessibility permission with settings link
- **hud**: Quit app after opening Accessibility settings

### Maintenance

- **hud**: Bump version to 0.6.5

## [hud-v0.6.4] — 2026-11-06

### Correctifs

- **hud**: Prompt for Accessibility and fallback to CGWindowList titles

### Maintenance

- **hud**: Bump version to 0.6.4

## [hud-v0.6.3] — 2026-11-06

### Correctifs

- **hud**: Fallback to unfiltered detection when Accessibility permission is missing

### Maintenance

- **hud**: Bump version to 0.6.3

## [hud-v0.6.2] — 2026-11-06

### Correctifs

- **hud**: Exclude lobby window from overlay detection

### Maintenance

- **hud**: Bump version to 0.6.2

## [2026.11.06-c2584e5] — 2026-11-06

### Performance

- **web**: Defer Sentry, parallelize app init, split SW prefetch

## [2026.11.06-4445271] — 2026-11-06

### Correctifs

- **parser**: Infer Betclic tournament summary from bounty-only elimination

### Fonctionnalités

- **spin**: Add AI session debrief and subFormat filtering for stats/leaks
- Expand TableFormat to 4 values (HU, 3-max, 6-max, full-ring)

## [2026.11.06-0c6e0a9] — 2026-11-06

### Correctifs

- **import**: Sort opponent stats by conflict key before batch upsert to prevent deadlocks

### Fonctionnalités

- **spin**: Add TournamentSubFormat.Spin classification and filtering
- **spin**: Add Spin sessions page with grouping, ROI, ITM and profit

## [2026.11.06-9ae08df] — 2026-11-06

### Correctifs

- **import**: Add missing 20th parameter (created_at) in batch tournament upsert

## [2026.11.06-d7158ce] — 2026-11-06

### Fonctionnalités

- **site**: Add blog infrastructure with first article
- **deploy**: Add independent site deployment workflow

## [2026.11.06-fe80070] — 2026-11-06

### Maintenance

- **web**: Update hud-latest.json to v0.6.1

## [hud-v0.6.1] — 2026-11-06

### Correctifs

- **i18n**: Add missing hudNote and hudExploitTips task labels (FR/EN/ES)
- **hud**: Normalize table name matching for multi-table overlay

### Maintenance

- **hud**: Bump version to 0.6.1

## [2026.11.06-ef2d373] — 2026-11-06

### Correctifs

- **backfill**: Add OrderBy before Take in entry attribution query
- **ef**: Add explicit sentinel for GameType to silence EF Core warning

### Documentation

- **deploy**: Add OTEL env vars to app.env.example

### Fonctionnalités

- **telemetry**: Add OpenTelemetry OTLP exporter for Grafana Cloud

## [2026.11.06-871eb98] — 2026-11-06

### Fonctionnalités

- **site**: Add Unibet and Betclic Spin & Rush to landing pages (FR/EN/ES)

### Performance

- **import**: Batch tournament and summary DB operations
- **import**: Increase batch chunk size from 500 to 2000

## [2026.11.05-7003d16] — 2026-11-05

### Correctifs

- **parser**: Handle Unibet freeroll, antes, decimal chips, sitting out
- **parser**: Provide Unibet tournament name to avoid NOT NULL violation
- **parser**: Normalize Unibet hero name to bare ID for account dedup
- **parser**: Use named regex group for Unibet hero name normalization
- **web**: Add Unibet to SUPPORTED_ROOMS test assertion
- **ai**: Send thinking between_tools for all models including Haiku

### Fonctionnalités

- **parser**: Support Betclic Spin & Rush format
- **import**: Infer tournament summaries from Betclic hand data
- **parser**: Support Unibet hand history and tournament summary format
- **web**: Add Unibet room logo and register in supported rooms

## [2026.11.05-6c4e2a7] — 2026-11-05

### Correctifs

- **ai**: Remove thinking disabled for Haiku HUD calls
- **hud**: Batch sync to respect 500 player server limit

## [2026.11.05-2ba6846] — 2026-11-05

### Maintenance

- **web**: Update hud-latest.json to v0.4.0
- **web**: Update hud-latest.json to v0.6.0

## [hud-v0.6.0] — 2026-11-05

### Fonctionnalités

- **hud**: Session recap modal with stats and leak summary
- **hud**: Hand tagging from mini-replayer with tagged hands panel
- **hud**: Session history with /sessions endpoint and companion UI
- **hud**: Coaching summary in overlay popup with weaknesses and exploit

### Maintenance

- **hud**: Bump version to 0.6.0

## [hud-v0.5.0] — 2026-11-05

### Fonctionnalités

- **hud**: Sync HUD stats to backend via POST /api/hud/sync
- **hud**: Web UI for HUD opponent stats with source toggle
- **hud**: Live leak detection during session
- **hud**: Mini-replayer with four-color cards and street navigation

### Maintenance

- **hud**: Bump version to 0.5.0

## [2026.11.05-4387866] — 2026-11-05

### Correctifs

- **hud**: Display name or email instead of user ID in account tab

### Fonctionnalités

- **hud**: Positional stats tracking (EP/MP/CO/BTN/SB/BB)
- **hud**: Session tracker with auto-detection, hero stats and live UI
- **hud**: Display positional stats in companion cards and overlay popup
- **hud**: AI exploit tips in overlay popup via backend Haiku endpoint

### Maintenance

- **hud**: Bump version to 0.4.0

## [2026.11.05-2a97bf1] — 2026-11-05

### Maintenance

- **web**: Update hud-latest.json to v0.3.2
- **deps-dev**: Bump electron

## [hud-v0.3.2] — 2026-11-05

### Correctifs

- **ci**: Replace heredocs with echo in hud-release workflow

### Maintenance

- **hud**: Bump version to 0.3.2

## [hud-v0.3.1] — 2026-11-05

### Fonctionnalités

- **hud**: SIGTERM graceful shutdown, auto-migrate DB schema, Winamax logo

### Maintenance

- **hud**: Bump version to 0.3.1

## [2026.11.05-3ba0c34] — 2026-11-05

### Correctifs

- **test**: Invalidate stats cache after backfill in integration test

### Performance

- **statistics**: Parallelize independent DB queries in stats and leaks
- **statistics**: Parallelize independent DB queries in stats and leaks

## [2026.11.05-a7e9b0c] — 2026-11-05

### Correctifs

- Clamp pot fraction to prevent numeric(5,4) overflow
- **deploy**: Prune old images before pull to prevent disk exhaustion

### Performance

- Increase hand facts backfill batch size from 2k to 5k

## [2026.11.05-154bf01] — 2026-11-05

### Correctifs

- Register EntryAttributionBackfill in DI container

### Documentation

- Mark postflop statistics as done in ADR-0006 and roadmap

### Fonctionnalités

- **statistics**: Add all-in adjusted BB/100
- **statistics**: Add river play stats (facts v10)

## [2026.11.05-277626b] — 2026-11-05

### Documentation

- Mark per-entry attribution as done in ADR-0006 and roadmap

### Fonctionnalités

- **tournaments**: Add per-entry attribution of hands
- **tournaments**: Show per-entry attribution on detail page

## [2026.11.05-d9be2ab] — 2026-11-05

### Correctifs

- **ci**: Fix heredoc variable interpolation in HUD release notes

### Fonctionnalités

- **download**: Redesign HUD download page with OS platform cards

### Maintenance

- **web**: Migrate Angular 21 → 22, TypeScript 6.0, Sentry 11.10
- **web**: Update hud-latest.json to v0.3.0

## [2026.11.05-0260ac0] — 2026-11-05

### Correctifs

- **i18n**: Add missing actions column label in references page

## [hud-v0.3.0] — 2026-11-05

### Correctifs

- **web**: Replace GitHub API call with static hud-latest.json on download page
- **coaching+dashboard**: Parameterize AI stakes context and respect game type toggle

### Fonctionnalités

- **coaching**: Add AI evaluation set with 21 cases (ADR-0008, ADR-0012)
- **leaks**: Add adjustable reference ranges (Elite-gated)
- **leaks**: Add squeeze detection for hero and opponents
- **sizing**: Add pot calculator and postflop c-bet sizing extraction
- **opponents**: Add postflop stats and squeeze exploit tips
- **hud**: Add postflop stats to HUD sidecar and Electron overlay
- **drill**: Add sizing step to c-bet drill after bet decision

### Maintenance

- **hud**: Bump version to 0.3.0

## [2026.11.05-0528e7e] — 2026-11-05

### Fonctionnalités

- **web**: Add HUD download link in navigation and sign-in page
- **web**: Add HUD Desktop row to subscription plan comparison
- **site+web**: Add HUD section to landing pages and fix download page i18n

## [2026.11.05-2fe649c] — 2026-11-05

### Maintenance

- **hud**: Bump version to 0.2.2

## [hud-v0.2.1] — 2026-11-04

### Correctifs

- **ci**: Handle spaces in HUD artifact filenames

### Maintenance

- **hud**: Bump version to 0.2.1

## [hud-v0.2.0] — 2026-11-04

### Correctifs

- **hud**: Use correct dev API port 5080
- **web**: Remove unused HudRelease import in download page

### Fonctionnalités

- **hud**: Add version bump scripts (patch/minor/major)
- **web**: Add /download page with GitHub Releases integration
- **hud**: Mirror releases to public repo for download page

### Maintenance

- **hud**: Bump version to 0.2.0

## [2026.11.04-f9592a7] — 2026-11-04

### Correctifs

- **hud**: Auth gate fully opaque — add global .hidden utility class

### Fonctionnalités

- **hud**: Add Pro plan gate, account page with credits and plan badge
- **hud**: Require authentication — login gate inspired by web sign-in page
- **hud**: Add email/password login to auth gate

### Refactoring

- **hud**: Remove Anthropic API key — AI notes route through backend only

## [2026.11.04-1f5f0e4] — 2026-11-04

### Fonctionnalités

- **hud**: Authenticate HUD via NutsIQ account and route AI notes through backend

## [2026.11.03-0e3a701] — 2026-11-03

### Correctifs

- **hud**: Make settings nav tabs responsive for 5 tabs
- **hud**: Silent in-place updates instead of full DOM rebuild
- **hud**: Fix AI note — disable thinking, increase max_tokens
- **web**: Display ∞ for breakeven when ROI is negative

### Fonctionnalités

- **hud**: AI auto-note via Claude API (Haiku)

## [2026.11.03-37768ef] — 2026-11-03

### Fonctionnalités

- **hud**: Persistent logs, auto-update, onboarding, WS feedback, E2E tests

## [hud-v0.1.0] — 2026-11-03

### Correctifs

- **ci**: Fix YAML syntax in release notes heredoc

## [2026.11.03-1be0897] — 2026-11-03

### CI/CD

- **hud**: Add cross-platform build workflow (macOS + Windows)

### Correctifs

- **hud**: Detect actual Winamax HH path on macOS and Windows
- **hud**: Skip partial hand residue in incremental file reads
- **hud**: Handle undefined stats values (NaN display)
- **hud**: Populate tableLastSeen on init so multi-table tabs show immediately
- **hud**: Close overlays when companion window is hidden to tray
- **hud**: Make multi-table tabs larger and more visible
- **hud**: Use explicit bright colors for table tabs text
- **hud**: Fix invisible tab text — remove broken font:inherit and --fs-base
- **hud**: Keep only Winamax in hand history room list
- **hud**: Notification panel not showing — add positioning, z-index and hidden rule
- **hud**: Include table name in all alert descriptions
- **hud**: Make settings nav tabs larger and more visible

### Fonctionnalités

- **hud**: Add sidecar service — file watcher, stats engine, WebSocket server
- **hud**: Add Electron companion panel with live opponent stats
- **hud**: Add overlay, table score, alerts, notes, coaching and customization
- **hud**: Add Electron packaging, tray icon and production sidecar support
- **hud**: Multi-table overlay — one overlay per Winamax window
- **hud**: Add notification bell with alert history panel
- **hud**: Add hand history directory selector in settings
- **hud**: Per-room hand history directory configuration
- **hud**: Configurable overlay stats from settings panel
- **hud**: Settings panel with menu navigation (Companion/Overlay/Fichiers)
- **hud**: Configurable alerts — type toggles, cooldown slider, notification sound
- **hud**: Auto-restart sidecar on crash with circuit breaker

## [2026.11.03-73afb16] — 2026-11-03

### Fonctionnalités

- **coaching**: Add tournament phase strategy (early/middle/late)

## [2026.11.02-2d5c186] — 2026-11-01

### Fonctionnalités

- **billing**: Enable Stripe Tax on checkout sessions

### Maintenance

- **billing**: Add Ultimate plan and top-up pack env vars, update CGV
- **brand**: Add complete brand kit for social media and stream overlays

## [2026.11.01-ea6e551] — 2026-11-01

### Correctifs

- **i18n**: Add missing translations for handCommentary and opponentCoaching AI tasks

## [2026.11.01-dcefb9f] — 2026-11-01

### Correctifs

- **replayer**: Display opponent screen names instead of positions

## [2026.11.01-2bb6b4d] — 2026-11-01

### Correctifs

- Correct brand logo links on EN/ES homepages and #tarifs anchor on outils
- Make c-bet drill expected answer deterministic instead of random

### Fonctionnalités

- **cbet-drill**: Add format toggle, persistence, progress integration and contextual explanations

## [2026.11.01-e2bdcea] — 2026-11-01

### Fonctionnalités

- **seo**: Add 12 individual tool landing pages for long-tail SEO

## [2026.11.01-e6cc25a] — 2026-11-01

### Correctifs

- **seo**: Align sitemap URLs with canonical .html and add x-default on tools

### Performance

- Add WebP screenshots and picture tags for all landing pages

## [2026.11.01-ee5602d] — 2026-11-01

### Correctifs

- Reorder cbet mocks for Playwright LIFO priority

## [2026.11.01-eef2815] — 2026-11-01

### Fonctionnalités

- Add screenshots to tools landing page and extend screenshot script

## [2026.11.01-3467658] — 2026-11-01

### Fonctionnalités

- Add Angular UI for bubble factor, variance, c-bet drill
- Wow design for variance widget and bubble factor slider
- Wow design for bubble factor calculator
- Wow design for C-bet drill page

### Maintenance

- Ignore .claude/ directory

## [2026.11.01-ee2b851] — 2026-11-01

### Fonctionnalités

- Add variance analysis, bubble factor, ICM push/fold and c-bet drills
- Add API endpoints for bubble factor, variance and c-bet drills
- Integrate ICM bubble factor into push/fold range display

## [2026.10.31-f6efa02] — 2026-10-31

### Correctifs

- Parse Betclic tournament ante header and post actions

## [2026.10.31-5e86e54] — 2026-10-31

### Fonctionnalités

- Add FSRS-4.5 spaced repetition scheduler for drill cards
- Add drill_cards table and FSRS store methods
- Integrate FSRS into drill spot selection and answer recording
- Show due drill reviews on dashboard

## [2026.10.31-4ed735d] — 2026-10-31

### Correctifs

- Handle concurrent tournament deletion in coverage backfill

## [2026.10.31-dcbf290] — 2026-10-31

### Fonctionnalités

- Add Betclic tournament hand history parsing
- Mark Betclic MTT as available on landing page

## [2026.10.31-6535979] — 2026-10-31

### Maintenance

- Replace Betclic logo with SVG version

## [2026.10.30-38d2177] — 2026-10-30

### Correctifs

- Remove unused Button import from AllInLuckPanel

## [2026.10.30-dc6b940] — 2026-10-30

### Fonctionnalités

- Modernize coaching panels with accent bar, animations and glow effects
- Add coach explanation panel to all-in luck chart

## [2026.10.30-f76001c] — 2026-10-30

### Fonctionnalités

- Add Replay button on tournament detail opening the poker table directly
- Expose poker room and show room logos on tournament and cash session detail
- Switch typography to Inter + Space Grotesk

## [2026.10.30-acaf1b9] — 2026-10-30

### Fonctionnalités

- Admin invitations with auto-grant on sign-up

## [2026.10.30-122d10c] — 2026-10-30

### Fonctionnalités

- Add robots.txt, sitemap.xml and OG meta tags for SEO

## [2026.10.30-86ad364] — 2026-10-30

### Correctifs

- Give SyncContactsAsync its own DI scope to prevent connection reuse race

## [2026.10.30-e7ffe4f] — 2026-10-30

### Fonctionnalités

- Improve AI coaching voice with persona, tone overlays, few-shot examples and headline cap
- Show AI credits remaining in the topbar with link to subscription

## [2026.10.29-50b77b5] — 2026-10-29

### Fonctionnalités

- Allow deleting tournaments without summary or result
- Gate opponent AI coaching behind Pro plan

## [2026.10.29-2743d36] — 2026-10-29

### Fonctionnalités

- AI opponent coaching and exploit tips on detail page

## [2026.10.29-5275977] — 2026-10-29

### Fonctionnalités

- Transparent profit breakdown, bounty P&L, status filter

## [2026.10.29-225f7ba] — 2026-10-29

### Performance

- Parallelize import workers and facts backfill for large uploads

## [2026.10.29-2997404] — 2026-10-29

### Correctifs

- **ci**: Pass output as CLI arg for git-cliff-action v4

## [2026.10.28-a794516] — 2026-10-28

### Correctifs

- Use --current instead of --unreleased for git-cliff release notes

## [2026.10.28-7a0e143] — 2026-10-28

### Documentation

- Add Brevo conversion campaign runbook and email templates

### Fonctionnalités

- Offer 14-day Stripe trial on first checkout
- Sync user contacts to Brevo on signup and plan change
- Sync import metrics to Brevo after facts computation

## [2026.10.28-c0b7013] — 2026-10-28

### Performance

- Cache statistics aggregate queries with IMemoryCache (30 min TTL)

## [2026.10.28-dad9acc] — 2026-10-28

### Performance

- Denormalize remaining hand columns to eliminate hands JOIN

## [2026.10.28-51d975c] — 2026-10-28

### Performance

- Denormalize game_type and started_at into hand_hero_facts

## [2026.10.28-8bc9052] — 2026-10-28

### Correctifs

- Resolve 504 timeout and make release step idempotent

## [2026.10.28-b299309] — 2026-10-28

### Correctifs

- **ci**: Remove apostrophe in jq single-quoted filter that broke shell parsing

## [2026.10.28-5d4ffdd] — 2026-10-28

### CI/CD

- Rename Discord test workflow to "Discord release"

### Correctifs

- **ci**: Simplify Discord announcement script to avoid shell quoting issues

## [2026.10.28-6a289a4] — 2026-10-28

### CI/CD

- Move Discord announcement into the release job

### Correctifs

- **ci**: Replace invalid secrets context in step `if` with shell guard

## [2026.10.28-ab5003d] — 2026-10-28

### Performance

- Skip LEFT JOIN on tournament_coverage for queries that don't need it

## [2026.10.28-75fde55] — 2026-10-28

### CI/CD

- Add Discord webhook for release announcements

### Fonctionnalités

- **site**: Activate Discord invite link on landing pages (FR/EN/ES)

## [2026.10.28-0ec74c8] — 2026-10-28

### Performance

- Split defence and vs-3-bet range queries (pair summary + format filter)

## [2026.10.28-6c24999] — 2026-10-28

### Performance

- Batch history week queries in progress page (6 → 1 SQL round-trip)

## [2026.10.28-78ccf31] — 2026-10-28

### Maintenance

- **deps**: Bump the npm_and_yarn group across 1 directory with 4 updates

## [2026.10.28-1f55e5a] — 2026-10-28

### Correctifs

- **web**: Stabilize @for array reference in poker-table (NG0956)

### Fonctionnalités

- **web**: Add angular-eslint and fix all 15 violations
- Add tournament review with AI hand-by-hand commentary

### Refactoring

- Extract shared logic from Winamax readers, coaching panels and endpoints

### Tests

- **web**: Add specs for wilson, push-fold ranges and room names
- **web**: Add specs for coaching errors, stack bounds, range grid and game type

## [2026.10.28-f106a01] — 2026-10-28

### Correctifs

- **opponents**: React to route param changes in detail page

### Fonctionnalités

- **opponents**: Add RFI, steal, fold-to-3bet, c-bet, fold-to-cbet, W$SD stats
- **opponents**: Add opponent stats backfill for pre-migration accounts
- **opponents**: Add notes, tags columns and fix GDPR reset/export
- **opponents**: Add REST API for opponent list, detail, notes and tags
- **opponents**: Add Angular page with list, detail, notes and tags
- **opponents**: Add opponent profile link in hand replayer

## [2026.10.27-39a76c9] — 2026-10-27

### Correctifs

- **i18n**: Add missing playerProfile AI task label in admin translations

## [2026.10.27-6443b9d] — 2026-10-27

### Correctifs

- **i18n**: Add missing Ultimate plan label in admin translations

## [2026.10.27-9cdd728] — 2026-10-27

### Correctifs

- **admin**: Add missing Ultimate option to grant access dropdown

## [2026.10.27-0956cc0] — 2026-10-27

### Correctifs

- **import**: Only aggregate opponent stats for newly inserted hands
- **tests**: Add missing opponent fields to replay test fixture

### Fonctionnalités

- **opponents**: Extract and store opponent stats at import with deterministic player type classification
- **opponents**: Display opponent profiles in the hand replayer
- **opponents**: Add ExploitAdjustment domain rules per player type
- **opponents**: Add ExploitDrill quiz for opponent type recognition and adjustments
- **opponents**: Enrich AI coaching prompts with opponent type labels

## [2026.10.27-46565b2] — 2026-10-27

### Correctifs

- **site**: Shrink monthly price font so amounts fit on one line

## [2026.10.27-68287bd] — 2026-10-27

### Correctifs

- **site**: Align pricing cards with CSS subgrid

## [2026.10.27-18353dd] — 2026-10-27

### Correctifs

- **infra**: Align StakesLevel EF config with migration default value
- **billing**: Align subscription tests with Ultimate plan for admins and billing-off

### Fonctionnalités

- **statistics**: Auto-regenerate stale player profile on load
- **billing**: Add Ultimate plan with 1000 AI credits and unlimited reviews
- **stakes**: Add StakesLevel to User model and propagate to services
- **stakes**: Propagate StakesLevel to all endpoints, services and frontend
- **stakes**: Replace opening ranges with GTO solver data and wire stakes to all training paths

## [2026.10.27-a811981] — 2026-10-27

### Fonctionnalités

- **statistics**: Add AI player profile detection with archetype classification

## [2026.10.26-9ebfd5f] — 2026-10-26

### Fonctionnalités

- **statistics**: Add stat popover with reference ranges and leak diagnosis

## [2026.10.26-986cacc] — 2026-10-26

### Fonctionnalités

- **coach**: Add multi-student dashboard with sparklines and notes

## [2026.10.26-35652ee] — 2026-10-26

### Correctifs

- **sign-in**: Fix Turnstile re-render and honeypot autofill on mode switch

## [2026.10.26-b9286fc] — 2026-10-26

### Correctifs

- **coaching**: Handle v3 leak stats in CoachingStore.Spot()

## [2026.10.24-3453bbb] — 2026-10-24

### Fonctionnalités

- **ranges**: Add vs 3-bet ranges (call/4-bet spot, Pro)

### Maintenance

- **db**: Add migration for vs 3-bet facts columns

## [2026.10.24-bb5bea7] — 2026-10-24

### Fonctionnalités

- **coaching**: Add strategy plan with gameType support (Elite)

## [2026.10.24-35d4fbb] — 2026-10-24

### Correctifs

- **shell**: Sync game type toggle with route on navigation

## [2026.10.23-d4cf2b1] — 2026-10-23

### Fonctionnalités

- **tools**: Add risk of ruin, Kelly criterion, observed winrate and bankroll recommendations to cash variance calculator
- **site**: Add tools listing pages (FR/EN/ES) and navigation links
- **tools**: Add visual gauges and enhanced rendering to all calculators
- **ui**: Add visual polish to dashboard, performance and statistics pages
- **ui**: Add visual polish to tournaments and cash sessions pages
- **ui**: Add visual polish to coach and leaks pages

## [2026.10.23-85f1dfc] — 2026-10-23

### Maintenance

- **legal**: Add share capital (1000 €)

## [2026.10.23-90134d9] — 2026-10-23

### Maintenance

- **legal**: Fill in mentions légales (NutsIQ SASU, siège, directeur)

## [2026.10.23-5b7c029] — 2026-10-23

### Maintenance

- **email**: Unify contact address to contact@nutsiq.com

## [2026.10.22-def44a2] — 2026-10-22

### Correctifs

- **nav**: Navigate to dashboard when switching game type

### Fonctionnalités

- **account,tools**: Add account data reset and cash variance calculator

## [2026.10.22-076a231] — 2026-10-22

### Correctifs

- **hands**: Include uncalled bet return in Betclic and PMU parser collections

### Fonctionnalités

- **ranges**: Add custom user-defined ranges (backend + API + types)
- **ranges,nav**: Add GameType to custom ranges and hide MTT-only tools in Cash Game
- **hands**: Display cash game amounts in euros instead of raw cents

## [2026.10.22-131fa42] — 2026-10-22

### Correctifs

- **csp**: Add Cloudflare Turnstile to connect-src
- **auth**: Load Turnstile script dynamically to avoid service worker interception
- **auth**: Bypass Angular service worker for Turnstile script load

## [2026.10.22-9f7a919] — 2026-10-22

### Fonctionnalités

- **auth**: Validate Turnstile action and hostname in siteverify

## [2026.10.22-d4db456] — 2026-10-22

### Correctifs

- **auth**: Update Turnstile site key

## [2026.10.22-1f83649] — 2026-10-22

### Correctifs

- **csp**: Allow Cloudflare Turnstile script and frame
- **test**: Update CSP assertion to include Cloudflare Turnstile domain

### Fonctionnalités

- **auth**: Extend Turnstile to login and add honeypot on all auth forms
- **auth**: Add Turnstile and honeypot to forgot-password form

## [2026.10.22-f5fba9c] — 2026-10-22

### Fonctionnalités

- **account**: Refactor settings page into tabbed layout with Google icon
- **auth**: Add Cloudflare Turnstile CAPTCHA on registration

## [2026.10.22-b04e152] — 2026-10-22

### Correctifs

- **shell**: Allow collapsing tools submenu on active route

## [2026.10.22-7060fd7] — 2026-10-22

### Fonctionnalités

- **tools**: Add Nash push/fold reference charts
- **tools**: Add Bounty PKO calculator for progressive knockout decisions
- **tools**: Add variance calculator for downswing analysis

## [2026.10.22-9db8085] — 2026-10-22

### Fonctionnalités

- **tools**: Add EV calculator comparing fold, call and raise

## [2026.10.22-1bc5536] — 2026-10-22

### Maintenance

- **deps**: Bump @modelcontextprotocol/sdk

## [2026.10.22-3777e11] — 2026-10-22

### Correctifs

- **import**: Corriger le guard du guide Betclic et compléter les étapes
- **ci**: Retry npm audit to absorb transient registry failures

## [2026.10.22-f33af29] — 2026-10-22

### Fonctionnalités

- **import**: Stepper, historique des imports et bandeau confiance

## [2026.10.21-89591d7] — 2026-10-21

### Correctifs

- **legal**: Corriger les tarifs Pro dans les CGV (14,90€/mois, 149€/an)

## [2026.10.21-4d7ea67] — 2026-10-21

### Documentation

- **legal**: Rédiger les CGV et compléter les mentions légales

## [2026.10.21-bfbd727] — 2026-10-21

### Fonctionnalités

- **coaching**: Sélection de tournois IA (backend + frontend)

### Refactoring

- **nav**: Regrouper les calculateurs dans un sous-menu Outils collapsible

## [2026.10.21-24980ca] — 2026-10-21

### Correctifs

- **ci**: Gérer l'absence de tag lors de la première GitHub Release
- **pwa**: Exclure /api/** des navigation URLs du service worker

### Fonctionnalités

- **pwa**: Transformer NutsIQ en Progressive Web App installable
- **onboarding**: Wizard 3 étapes pour les nouveaux utilisateurs

## [2026.10.21-d0b85f7] — 2026-10-21

### CI/CD

- Bump actions/checkout et setup-node vers v5 (Node.js 24)

### Correctifs

- Sélecteur room stable + cohérences landing page
- **tests**: Compléter les mocks après ajout de purchasedCreditsBalance et rooms
- **tests**: Implémenter ListRoomsAsync dans les stubs ITournamentReadStore
- Corriger l'avertissement de traduction manquante et NG0956 sur le graphique
- **line-chart**: Clé de tracking basée sur les données, pas sur la géométrie SVG
- **playing-card**: Logo NutsIQ plus grand et plus lisible sur le dos
- **web**: Corriger les erreurs de build introduites par le filtre format SNG/MTT
- **import**: Persister sub_format dans poker.tournaments à l'import
- **tournaments**: Lire sub_format depuis la DB au lieu de recalculer depuis mode
- **export**: Inclure les plans par sous-format MTT/SNG dans l'export GDPR
- **web**: Afficher les invitations révoquées comme telles dans le compte
- **identity**: Exclure les invitations révoquées de ListByStudentAsync
- **tools**: Supprimer l'import Button inutilisé dans PotOddsPage
- **bankroll**: Corriger le type de params dans getCoaching
- **tests**: Désactiver Sentry dans ApiFactory pour éviter ArgumentNullException
- **sentry**: Désactiver proprement Sentry quand le DSN n'est pas configuré
- **i18n**: Ajouter le libellé monthlyReport dans la page admin

### Documentation

- Idées d'upsell produit NutsIQ
- **site**: Add UI overview page with screenshots
- Add ui-overview.html source in docs/

### Fonctionnalités

- Améliorations coach et filtre par room
- **landing**: Débrief de session cash mis en avant sur Elite
- **landing**: Évolution des stats mois par mois mise en avant sur Elite
- Packs de crédits IA à l'achat unique (upsell)
- Pack Series (250 crédits), redesign upsell et filtre room par type de jeu
- **poker-table**: Feutre premium avec double rail et profondeur améliorée
- **poker-table**: Watermark NutsIQ.com sur le feutre
- **playing-card**: Logo NutsIQ (staircase mark) sur le dos des cartes
- **poker-table**: Animation de distribution améliorée
- **tournaments**: Filtre par format SNG / MTT dans la liste de tournois
- **tournaments**: Affiche le mode (sng/tt/mtt) dans le détail du tournoi
- **winamax**: Parse cash game hand histories
- **coaching**: Prompts distincts MTT et cash game
- **coaching**: Prompts distincts MTT, MTT rebuy, SNG et bounty
- **progress**: Plan hebdomadaire par sous-format de tournoi (MTT / SNG)
- **coaching**: Propager SubFormat au WeekReview — instructions MTT/SNG/RebuyMTT distinctes
- **web/progress**: Sélecteur de sous-format MTT/SNG dans le plan de la semaine
- **site**: Add demo slideshow page and hero entrance animations
- **site**: Mise à jour couverture rooms et formats
- **site**: Ajout icône Discord et doc de création du serveur
- **backend**: Accès coach en lecture seule via token d'invitation
- **web**: Accès coach côté élève et page de consultation
- **web**: Page coach — onglets Leaks, Statistiques, Progression
- **backend**: Notifications hebdomadaires par email
- **tools**: Calculateurs ICM, Pot Odds, M-Ratio et Équité des ranges
- **bankroll**: Conseil IA de gestion de bankroll
- **landing**: Versions EN et ES de la landing page avec sélecteur de langue
- Intégration Sentry backend et nettoyage modèle IA
- **statistics**: Statistiques postflop détaillées avec détection de leaks
- **cd**: Déploiement automatique sur Scaleway après CI
- **coaching**: Rapport mensuel IA et correction wording pot odds
- **ci**: GitHub Release automatique après chaque déploiement

### Maintenance

- Mise en place du changelog automatique via git-cliff

### Performance

- **stats**: JOIN TournamentRecord uniquement quand subFormat est filtré

### Refactoring

- **coaching**: Propager SubFormat depuis TournamentDetail au lieu de re-dériver depuis Mode

### Tests

- **winamax**: Golden tests pour les SNG Winamax (Double or Nothing)
- **web**: Add Playwright E2E tests and documentation screenshot tool
- **identity**: CoachInvitationService — create, revoke, list, resolve


