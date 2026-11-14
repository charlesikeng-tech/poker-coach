# NutsIQ — Project context

Online poker coaching platform — hand history analysis, leak detection, AI-powered debriefs, opponent profiling, training drills.

## Stack

- **Backend**: .NET 10, C# latest, ASP.NET Core Minimal API, EF Core + PostgreSQL, xUnit
- **Frontend**: Angular 22, TypeScript strict, Signals + OnPush, SCSS, Transloco i18n, Playwright E2E
- **AI**: Claude Sonnet 5.5 via Anthropic SDK — coaching debriefs, leak explanations, opponent exploits
- **Infra**: Docker, GHCR, Scaleway VPS, GitHub Actions CI/CD, Sentry (front + back)

## Repository layout

```
backend/
  src/
    PokerCoach.Api/            # Minimal API endpoints, DI, middleware
    PokerCoach.Application/    # Use cases, coaching services, AI prompts, stores
    PokerCoach.Domain/         # Poker domain: cards, ranges, ICM, leaks, analysis
    PokerCoach.HandHistories/  # Hand history parsers (Winamax, PMU, etc.)
    PokerCoach.Infrastructure/ # EF Core, Anthropic client, email, storage
  tests/
    PokerCoach.Api.Tests/
    PokerCoach.Application.Tests/
    PokerCoach.ArchitectureTests/
    PokerCoach.HandHistories.Tests/
    PokerCoach.IntegrationTests/
web/
  src/app/
    core/       # Auth, i18n, navigation, theme, poker utilities
    shared/     # Reusable UI components (poker-table, charts, buttons, icons)
    features/   # Feature pages (tournaments, leaks, hands, coaching, training…)
  e2e/          # Playwright E2E tests + fixtures
deploy/scaleway/  # Docker compose, deploy script
.github/workflows/ # CI, site deploy, Discord release, HUD release
```

## Key commands

```bash
# Backend
cd backend && dotnet build          # Build all projects
cd backend && dotnet test           # Run all tests (~670+)
cd backend && dotnet format --verify-no-changes  # Check formatting

# Frontend
cd web && npm start                 # Dev server on localhost:4200
cd web && npm run build             # Production build
cd web && npm run e2e               # Playwright E2E tests
cd web && npx prettier --check .    # Check formatting

# Deploy
# CI builds Docker images → GHCR → SSH deploy to Scaleway
# deploy/scaleway/deploy.sh <sha>          Full deploy
# deploy/scaleway/deploy.sh --edge-only <sha>  Site only
```

## Conventions

- **Commits**: conventional commits (`feat`, `fix`, `chore`, `docs`, `refactor`, `test`, `ci`)
- **Formatting**: `dotnet format` (backend), `prettier --write` (frontend) — run before every commit
- **Tests**: xUnit (backend), Playwright (E2E) — run relevant tests before committing
- **i18n**: all user-facing text via Transloco (`en.json`, `fr.json`) — never hardcode strings in templates
- **CSS**: SCSS with design tokens (`--space-*`, `--font-size-*`, `--accent-*`), `glass` class for cards
- **Components**: standalone, OnPush, signals for state, `output()` for events
- **API pattern**: Minimal API endpoint classes, async with CancellationToken, structured logging
- **Domain**: poker logic in `PokerCoach.Domain`, no framework dependencies
- **AI coaching**: guard pattern (Reserve → Call → Settle), prompts in Application/Coaching/
