# Deploy guide

Show the deployment status and guide through the deploy process.

Steps:
1. Check the current branch and latest commit: `git log --oneline -3`.
2. Check CI status: `gh run list --limit 3`.
3. Remind the deploy commands:
   - Full deploy: CI pushes to GHCR on `main`, then SSH deploys via `deploy.sh <sha>`.
   - Site-only: `deploy.sh --edge-only <sha>` (landing page only, no migration).
   - The deploy script is synced to the server via base64 encoding in the CI workflow.
4. If $ARGUMENTS contains "status": check the latest deploy run and its result.
5. If $ARGUMENTS contains "rollback": explain how to rollback (re-deploy a previous SHA).

Do NOT trigger any deploy without explicit authorization.
