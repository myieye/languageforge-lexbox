# ends when the runs are all complete or after N minutes
N=$1; shift
for i in $(seq $N); do sleep 60; c=0; for r in "$@"; do s=$(gh api repos/myieye/languageforge-lexbox/actions/runs/$r --jq .status 2>/dev/null); [ "$s" = completed ] && c=$((c+1)); done; [ $c = $# ] && break; done
for r in "$@"; do gh api repos/myieye/languageforge-lexbox/actions/runs/$r --jq '"\(.id) \(.name) \(.head_branch) \(.status) \(.conclusion)"'; done; date -u
(cd "$(mktemp -d)" && claude -p "Reply with ok" --model haiku --output-format stream-json --verbose --tools "" --strict-mcp-config </dev/null) | grep '"rate_limit_event"' | jq -c '.rate_limit_info.unifiedWindows|[.five_hour.utilization,.seven_day.utilization]'
