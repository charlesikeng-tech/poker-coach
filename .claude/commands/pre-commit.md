# Pre-commit checks

Run all checks required before committing, in order. Stop at the first failure.

## Steps

### 1. Detect changed areas
```bash
git diff --cached --name-only 2>/dev/null || git diff --name-only HEAD
```
Determine if changes are in `backend/`, `web/`, or both.

### 2. Backend formatting (if backend changed)
```bash
cd backend && dotnet format --verify-no-changes
```
If it fails, run `dotnet format` to fix, then show the fixed files.

### 3. Frontend formatting (if web changed)
```bash
cd web && npx prettier --check .
```
If it fails, run `npx prettier --write .` on the changed files, then show what was fixed.

### 4. Backend build (if backend changed)
```bash
cd backend && dotnet build --no-restore
```
Stop on failure — fix compilation errors before proceeding.

### 5. Backend tests (if backend changed)
```bash
cd backend && dotnet test --no-build
```
Report test results. If tests fail, show the failing tests with output.

### 6. E2E tests (if web changed, only if $ARGUMENTS contains "e2e")
```bash
cd web && npm run e2e
```
Only run if explicitly requested (they're slow). Otherwise, remind that E2E tests should be run for UI changes.

### 7. Diff review
Run `git diff --cached` (or `git diff HEAD`) and do a quick scan for:
- Debug code (`console.log`, `debugger`, `TODO`, `HACK`)
- Secrets or hardcoded credentials
- Unintended file changes
- Files that should not be committed (`.env`, large binaries)

### 8. Summary
Report:
- ✅ / ❌ for each step that ran
- Files ready to commit
- Any warnings (skipped E2E, debug code found, etc.)

Do NOT commit — just report readiness.
