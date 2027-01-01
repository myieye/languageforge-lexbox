#!/bin/bash
# tick.sh RUN...: time, quota, runs, lab heads; finishes within about a minute
cd /home/user/languageforge-lexbox; date -u; /tmp/run/q.sh | jq -c '[.f.utilization,.w.utilization]'
for r in "$@"; do timeout 20 gh api repos/myieye/languageforge-lexbox/actions/runs/$r --jq '[.id,.name,.head_branch,.head_sha[0:9],.status,.conclusion]|@tsv'; timeout 20 gh api "repos/myieye/languageforge-lexbox/actions/runs/$r/jobs?per_page=60" --jq '[.jobs[]|select(.conclusion!="success" and .conclusion!="skipped")]|"  left \(length); red: \([.[]|select(.conclusion!=null)|.name+"="+.conclusion]|join("; "))"'; done
git ls-remote origin | grep -E 'claude/(everything|lab-(batch36.*|open-faults|bigproject|release1.*|texts-36))$'
