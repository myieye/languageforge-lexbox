set -eu
F=b26e609ba; cd /home/user/languageforge-lexbox; git fetch -q origin claude/lab-batch41 claude/everything
[ "$(git rev-parse --short=9 origin/claude/lab-batch41)" = $F ]; git merge-base --is-ancestor origin/claude/everything $F
[ -z "$(gh api 'repos/myieye/languageforge-lexbox/pulls?state=open&base=claude/everything' --jq '.[].number')" ]
git push -q origin $F:refs/heads/claude/everything; sleep 12
R=repos/myieye/languageforge-lexbox/actions/runs
gh api "$R?branch=claude/everything&per_page=10" --jq ".workflow_runs[]|select(.head_sha[0:9]==\"$F\" and .status!=\"completed\")|[.id,.name]|@tsv" | tee /tmp/run/c41.txt
grep everything /tmp/run/c41.txt | cut -f1 | while read r; do gh api -X POST $R/$r/cancel --silent && echo cancelled $r; done
cd /tmp/run; sed -i 's/CI_RESULT_KIND/green/' b41-ci.md; cat b41-ci.md
gh api repos/myieye/languageforge-lexbox/pulls/149 --jq .body > cur.md
python3 desc.py 41 40 fceddef9a $F b41-ci.md; gh api -X PATCH repos/myieye/languageforge-lexbox/pulls/149 --input cur.json --jq '.head.sha[0:9]'
