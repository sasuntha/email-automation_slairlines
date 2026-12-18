#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export PATH="${DOTNET_ROOT:-$HOME/.dotnet}:$PATH"
export ASPNETCORE_ENVIRONMENT=Development
export ASPNETCORE_URLS=http://127.0.0.1:5099
export Database__Provider=Sqlite
export ConnectionStrings__Default="Data Source=/tmp/outlook-only-smoke.db"
export Ai__Provider=Rules
export Auth__Mode=Dev
export Graph__TenantId=
export Graph__ClientId=
export Graph__ClientSecret=
export Graph__Mailbox=

dotnet build "$ROOT_DIR/src/EmailAutomation.Api/EmailAutomation.Api.csproj"

dotnet "$ROOT_DIR/src/EmailAutomation.Api/bin/Debug/net8.0/EmailAutomation.Api.dll" >/tmp/outlook-only-api.log 2>&1 &
API=$!
trap 'kill "$API" 2>/dev/null || true' EXIT

for _ in $(seq 1 30); do
  if curl -sf -m 2 http://127.0.0.1:5099/api/health >/dev/null; then break; fi
  sleep 1
done

status=$(curl -s -o /tmp/outlook-only-response.json -w '%{http_code}' \
  -H 'X-Dev-Role: Administrator' \
  -H 'Content-Type: application/json' \
  -X POST http://127.0.0.1:5099/api/cases/1/reply \
  -d '{}')

if [[ "$status" != "410" ]]; then
  cat /tmp/outlook-only-response.json
  echo "Expected legacy portal reply endpoint to return 410; got $status"
  exit 1
fi

echo "Legacy portal reply endpoint correctly returns 410 Gone."
