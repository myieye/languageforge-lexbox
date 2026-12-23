#!/usr/bin/env bash
# Asks each running lexbox server for its version and fails unless it is the expected one.
set -euo pipefail
expected="$1"
failed=0

check() { # name, deployment, port, path
  local forward actual
  kubectl port-forward -n languagedepot "deployment/$2" "18080:$3" >/dev/null 2>&1 &
  forward=$!
  actual=$(curl -sS --retry 30 --retry-delay 1 --retry-connrefused --max-time 60 -i "http://localhost:18080$4" |
    tr -d '\r' | awk -F': *' 'tolower($1) == "lexbox-version" { print $2; exit }') || true
  kill "$forward"
  wait "$forward" 2>/dev/null || true
  if [ "$actual" = "$expected" ]; then
    echo "$1 runs $actual"
  else
    echo "::error::$1 reports version '$actual' instead of '$expected'"
    failed=1
  fi
}

check lexbox-api lexbox 5158 /api/healthz
check lexbox-fw-headless fw-headless 8081 /api/healthz
check lexbox-ui ui 3000 /healthz
check lexbox-hgweb hg 8088 /command/health/healthz
exit $failed
