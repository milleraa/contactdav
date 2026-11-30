#!/usr/bin/env bash
# Starts the backend with the built frontend for an e2e run.
# Fresh DB on every start; the Basic credentials match playwright.config.ts.
set -euo pipefail
cd "$(dirname "$0")/.."

DB=$(mktemp)
trap 'rm -f "$DB" "$DB-wal" "$DB-shm"' EXIT

npm --prefix web run build --silent
dotnet build --nologo -v q src/ContactDav.Server

env \
  "Database:Path=$DB" \
  'Auth:Username=e2e' \
  'Auth:Password=e2e-pass' \
  'ASPNETCORE_URLS=http://localhost:5199' \
  dotnet run --no-build --no-launch-profile --project src/ContactDav.Server &
server_pid=$!
trap 'kill "$server_pid" 2>/dev/null || true; wait "$server_pid" || true; exit 1' INT TERM
wait "$server_pid"
