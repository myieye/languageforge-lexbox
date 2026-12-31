#!/bin/bash
# wait-ci RUN MAXMIN: ends when the run completes or a job fails, or after MAXMIN minutes
cd /home/user; end=$(( $(date +%s) + $2*60 ))
while [ $(date +%s) -lt $end ]; do
 s=$(gh api repos/myieye/languageforge-lexbox/actions/runs/$1 --jq '.status+" "+(.conclusion//"")' 2>/dev/null)
 [[ $s == completed* ]] && break; sleep 90
done
date -u +%H:%M; echo "$s"
gh api "repos/myieye/languageforge-lexbox/actions/runs/$1/jobs?per_page=60" --jq '.jobs[]|select(.conclusion!="success")|[.id,.name,.status,.conclusion]|@tsv'
