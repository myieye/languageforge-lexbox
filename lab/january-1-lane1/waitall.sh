#!/bin/bash
# waitall.sh RUN...: ends when all are completed or one has failed, or after 50 minutes
cd /home/user/languageforge-lexbox
for i in $(seq 100); do n=0; bad=; out=
 for r in "$@"; do s=$(gh api repos/myieye/languageforge-lexbox/actions/runs/$r --jq '"\(.status) \(.conclusion) \(.id) \(.name) \(.head_branch)"' 2>/dev/null); out="$out$s"$'\n'; case "$s" in "completed success"*) n=$((n+1));; completed*) bad=1;; esac; done
 [ $n = $# ] || [ -n "$bad" ] && break; sleep 30; done; echo "$out"; date -u
