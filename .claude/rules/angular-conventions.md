# Angular conventions — NutsIQ frontend

## Versions

- Angular 22, TypeScript strict, Node via `packageManager` field.
- Key deps: `@jsverse/transloco` (i18n), `lucide` (icons), Playwright (E2E).

## Component patterns

- All components: **standalone**, **OnPush** change detection.
- State: **Signals** (`signal()`, `computed()`, `effect()`). No manual `ChangeDetectorRef`.
- Events: `output()` function, not `@Output() EventEmitter`.
- Inputs: `input()` / `input.required()` function syntax.
- Host bindings: via `host: {}` metadata, not `@HostBinding`.

## Structure

```
src/app/
  core/       # Singletons: auth, i18n, navigation, theme, poker utils
  shared/     # Reusable UI: poker-table, line-chart, buttons, icons, cards
  features/   # One folder per page/feature, lazy-loaded via routes
```

- Feature folder: `feature-name.ts` (component), `.html`, `.scss`, optionally `-api.ts` (HTTP service).
- Shared components: `shared/ui/<name>/<name>.ts`.

## Styling

- SCSS with design tokens: `--space-*`, `--font-size-*`, `--accent-*`, `--surface-*`.
- `glass` class for card panels, `page-enter` for page transition animations.
- Component styles scoped via Angular encapsulation; use `::ng-deep` only in drawer overrides.
- Budget: anyComponentStyle warning 12kB, error 16kB.

## i18n

- All user-facing text via Transloco: `*transloco="let t; prefix: 'pages.xxx'"`.
- Translation files: `src/assets/i18n/{en,fr}.json`.
- Never hardcode strings in templates.

## Testing

- E2E: Playwright (`web/e2e/`), `fixtures.ts` for shared helpers (`stubApiCalls`, `mockAuthenticated`).
- Route mocks via `page.route('**/api/...')` — register catch-all first, specifics after (LIFO).
- `npx prettier --check .` then `--write` before every commit.

## Known gotchas

- `page-enter` animation uses `animation-fill-mode: backwards` (not `both`) to avoid breaking `position: fixed` in child routes (see commit 8d6c64c).
- Hand replay drawer: duplicated in 3 pages (tournaments, leaks, spin-sessions) — keep SCSS in sync.
