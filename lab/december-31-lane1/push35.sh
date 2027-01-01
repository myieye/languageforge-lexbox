#!/bin/bash
set -eu
F=3ef316763
cd /home/user/languageforge-lexbox; git fetch -q origin
git merge-base --is-ancestor origin/claude/everything $F
[ -z "$(gh api 'repos/myieye/languageforge-lexbox/pulls?state=open&base=claude/everything' --jq '.[].number')" ]
git push -q origin $F:refs/heads/claude/everything; git fetch -q origin
cd /tmp/run
grep 'this state' b35-rows.md
gh api repos/myieye/languageforge-lexbox/pulls/149 --jq .body > cur.md
python3 desc.py 35 34 63ee5914a $F b35-ci.md
gh api -X PATCH repos/myieye/languageforge-lexbox/pulls/149 --input cur.json --jq '.head.sha[0:9]'
