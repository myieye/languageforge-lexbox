set -eu
cd /home/user/languageforge-lexbox; git fetch -q origin claude/lab-batch40 claude/lab-batch40-history-test claude/everything
T=$(git rev-parse --short=9 origin/claude/lab-batch40-history-test)
git merge-base --is-ancestor 9d1439a89 $T; git merge-base --is-ancestor origin/claude/everything $T
git diff --stat 9d1439a89 $T | cat
git push -q origin $T:refs/heads/claude/lab-batch40; git push -q origin $T:refs/heads/claude/everything; sleep 12
R=repos/myieye/languageforge-lexbox/actions/runs
gh api "$R?branch=claude/everything&per_page=10" --jq ".workflow_runs[]|select(.head_sha[0:9]==\"$T\" and .status!=\"completed\")|[.id,.name]|@tsv" > /tmp/run/c40.txt; cat /tmp/run/c40.txt
grep 'everything' /tmp/run/c40.txt | cut -f1 | while read r; do gh api -X POST $R/$r/cancel --silent && echo cancelled $r; done
echo $T
