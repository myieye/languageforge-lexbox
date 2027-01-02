set -eu
F=327952f73; cd /home/user/languageforge-lexbox; R=repos/myieye/languageforge-lexbox
[ "$(git rev-parse --short=9 origin/claude/lab-batch42)" = $F ]; [ "$(git rev-parse --short=9 origin/claude/everything)" = b26e609ba ]
git merge-base --is-ancestor origin/claude/everything $F
[ -z "$(gh api "$R/pulls?state=open&base=claude/everything" --jq '.[].number')" ]
git push -q origin $F:refs/heads/claude/everything; sleep 12
# the same commit is tested already
gh api "$R/actions/runs?branch=claude/everything&per_page=10" --jq ".workflow_runs[]|select(.head_sha[0:9]==\"$F\" and .status!=\"completed\")|[.id,.name]|@tsv" | tee /tmp/run/c42.txt
cd /tmp/run; grep -E 'Fork everything|Fork FwLite$|Fork API' c42.txt | cut -f1 | while read r; do gh api -X POST $R/actions/runs/$r/cancel --silent && echo cancelled $r; done
sed -i 's/CI_RESULT/Fork FwLite 53198000250, Fork API 53198002587 and the kind run 53198005163 are green./' b42-ci.md; cat b42-ci.md
gh api $R/pulls/149 --jq .body > cur.md; python3 desc.py 42 41 b26e609ba $F b42-ci.md
gh api -X PATCH $R/pulls/149 --input cur.json --jq '.head.sha[0:9]+" "+.state'
