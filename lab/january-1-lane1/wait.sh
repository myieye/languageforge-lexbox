#!/bin/bash
# wait.sh RUN...: ends as soon as one of the runs is completed, or after 50 minutes
cd /home/user/languageforge-lexbox
for i in $(seq 100); do for r in "$@"; do s=$(gh api repos/myieye/languageforge-lexbox/actions/runs/$r --jq 'select(.status=="completed")|"\(.id) \(.name) \(.head_branch) \(.conclusion)"' 2>/dev/null); [ -n "$s" ] && echo "$s" && d=1; done; [ -n "$d" ] && break; sleep 30; done; date -u
