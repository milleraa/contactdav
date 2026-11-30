#!/usr/bin/env bash
# Starts the backend with the built frontend for an e2e run.
# Fresh DB on every start; the Basic credentials match playwright.config.ts.
set -euo pipefail
cd "$(dirname "$0")/.."

DB=/tmp/opencode/contactdav-e2e.db
rm -f "$DB" "$DB-wal" "$DB-shm"

npm --prefix web run build --silent
dotnet build --nologo -v q src/ContactDav.Server

exec env \
  "Database:Path=$DB" \
  'Auth:Username=e2e' \
  'Auth:Password=e2e-pass' \
  'ASPNETCORE_URLS=http://localhost:5199' \
  dotnet run --no-build --no-launch-profile --project src/ContactDav.Server
