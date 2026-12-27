# push.sh "message" : scripts, notes and results to the lab branch
W=/home/user/wt-mut; D=$W/lab-notes/mutation-2; mkdir -p $D/hand; cd /tmp/x/mut2
cp notes.md env.sh run2.py cov.py hs.py hand/../runV.sh getdll.sh push.sh crdt1.json sync1.json sync2.json res*.json $D/ 2>/dev/null; cp hand/hand.py hand/*[a-z].py hand/*.map $D/hand/
cd $W; git add lab-notes/mutation-2 && git commit -q -m "$1

Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_01AM78WFM4ZcDUDv6jYKnmTa" 2>&1 | tail -2; git fetch -q; git push -q -u origin claude/lab-mutation-round-2 2>&1 | tail -2; git log --oneline -1; git status -sb | head -2
