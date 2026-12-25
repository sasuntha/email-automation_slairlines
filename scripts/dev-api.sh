#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export ASPNETCORE_URLS="${ASPNETCORE_URLS:-http://127.0.0.1:5099}"
export ASPNETCORE_ENVIRONMENT="${ASPNETCORE_ENVIRONMENT:-Development}"
dotnet run --project "$ROOT/src/EmailAutomation.Api" --no-launch-profile
