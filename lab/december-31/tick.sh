#!/bin/bash
sleep ${1:-2400}; date -u; uptime
(cd "$(mktemp -d)" && claude -p "Reply with ok" --model haiku --output-format stream-json --verbose --tools "" --strict-mcp-config </dev/null 2>/dev/null) | jq -r 'select(.type=="rate_limit_event").rate_limit_info.unifiedWindows | "\(.five_hour.utilization) \(.seven_day.utilization)"' | tail -1
