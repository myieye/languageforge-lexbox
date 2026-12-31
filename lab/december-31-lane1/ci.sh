#!/bin/bash
# ci.sh SECONDS RUN...: waits until all runs are done or time is up, then lists what isn't green
end=$((SECONDS+$1)); shift; R=repos/myieye/languageforge-lexbox/actions/runs
while :; do n=0; for r in "$@"; do [ "$(gh api $R/$r --jq .status 2>/dev/null)" = completed ] || n=$((n+1)); done; [ $n = 0 ] || [ $SECONDS -gt $end ] && break; sleep 120; done
date -u; for r in "$@"; do gh api $R/$r --jq '[.id,.name,.status,.conclusion]|@tsv'; gh api "$R/$r/jobs?per_page=100" --jq '.jobs[]|select(.conclusion!="success" and .conclusion!="skipped")|"   \(.id) \(.name) \(.status) \(.conclusion)"'; done
