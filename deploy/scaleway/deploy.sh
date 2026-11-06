#!/usr/bin/env bash
# Deploys one release on the instance (ADR-0019): pull the images built by CI for that commit, apply the
# migrations, then replace the containers.
#
# Usage:
#   ./deploy.sh <git sha | main>               Full deploy (app + edge + migrations)
#   ./deploy.sh --edge-only <git sha | main>    Site-only deploy (edge container only, no migration)
set -euo pipefail
cd "$(dirname "$0")"

edge_only=false
if [[ "${1:-}" == "--edge-only" ]]; then
  edge_only=true
  shift
fi

release="${1:?usage: ./deploy.sh [--edge-only] <git sha | main>}"
test -f .env && test -f app.env || { echo "Missing .env or app.env (see env.example, app.env.example)." >&2; exit 1; }
previous="$(sed -n 's/^RELEASE=//p' .env)"

sed -i "s/^RELEASE=.*/RELEASE=${release}/" .env
label=""; $edge_only && label=" [edge-only]"
echo "Deploying ${release} (was ${previous:-none})${label}"

# Remove unused images older than 24 h to prevent disk exhaustion.
docker image prune -a --filter "until=24h" -f >/dev/null 2>&1 || true

if $edge_only; then
  # Site-only: pull and restart the edge (Caddy + landing page) container only.
  docker compose pull edge
  docker compose up -d edge
  echo "Edge deployed (${release}). Site updated without touching the app."
  docker image prune -f >/dev/null
  exit 0
fi

docker compose pull app edge
# Migrations first, while the previous version still serves: they must stay backward compatible (ADR-0011).
docker compose --profile release run --rm migrate
docker compose up -d --remove-orphans

# The app image has no shell: readiness is checked from the edge container.
for _ in $(seq 1 45); do
  if docker compose exec -T edge wget -q -O /dev/null http://app:8080/health/ready 2>/dev/null; then
    echo "Release ${release} is ready."
    docker image prune -f >/dev/null
    exit 0
  fi
  sleep 2
done

echo "Release ${release} is not ready after 90 s. Logs: docker compose logs --tail 200 app" >&2
echo "To go back: ./deploy.sh ${previous} (migrations already applied stay: they are backward compatible)." >&2
exit 1
