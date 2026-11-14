# Git workflow — NutsIQ

## Branches

- `main` is the production branch. All work lands on `main` (trunk-based).
- Feature branches only when explicitly requested.

## Commits

- Conventional commits: `feat(scope)`, `fix(scope)`, `chore`, `docs`, `refactor`, `test`, `ci`.
- Scopes: `web`, `api`, `domain`, `infra`, `ci`, `deploy`.
- Co-author line required when Claude generates the commit.

## Pre-commit checklist

1. `cd backend && dotnet format --verify-no-changes` — fix with `dotnet format` if needed.
2. `cd web && npx prettier --check .` — fix with `npx prettier --write <files>`.
3. Run relevant tests (`dotnet test`, `npm run e2e`).
4. Review the diff: no unintended changes, no secrets, no debug code.

## CI pipeline

- `ci.yml`: backend build+test, frontend build+lint, Docker build+push to GHCR, deploy to Scaleway.
- `site.yml`: landing page deploy (edge-only).
- `discord-release.yml`: Discord webhook on GitHub Release.
- Deploy uses `appleboy/ssh-action` with base64-encoded scripts via envs.

## No-go without explicit authorization

- Force push, rebase on main, merge commits.
- Dependency updates, lock file changes.
- CI workflow modifications.
- Production data access, secret changes.
