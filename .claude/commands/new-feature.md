# Scaffold a new Angular feature

Create the boilerplate for a new feature page following NutsIQ conventions.

Input: $ARGUMENTS — the feature name (kebab-case, e.g. "session-notes")

Generate:
1. `web/src/app/features/<name>/<name>-page.ts` — standalone component, OnPush, signals, Transloco
2. `web/src/app/features/<name>/<name>-page.html` — template with `*transloco`, `page-enter`, glass cards
3. `web/src/app/features/<name>/<name>-page.scss` — `:host { display: block; }` + standard layout
4. `web/src/app/features/<name>/<name>-api.ts` — HTTP service with `inject(HttpClient)`, Promise-based
5. Route entry in `app.routes.ts` (lazy-loaded)
6. i18n keys in `en.json` and `fr.json` under `pages.<name>`

Follow the conventions in `.claude/rules/angular-conventions.md`. Use existing features as reference (e.g. `tournaments/`, `leaks/`).

Present the plan and wait for validation before writing files.
