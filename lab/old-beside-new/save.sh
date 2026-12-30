#!/bin/bash
D=/home/user/wt/oldnew/lab/old-beside-new; cd /tmp/run/obn; cp src/OldBesideNew.csproj $D/OldBesideNew.csproj.txt; cp src/Program.cs $D/Program.cs.txt; cp src/Edits.cs $D/Edits.cs.txt; cp *.py *.sh /tmp/run/obn-h.sh /tmp/run/obn-build.sh $D/; [ -f README.md ] && cp README.md $D/
cd /home/user/wt/oldnew; git add -A lab; git commit -qm "$1

Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_01AM78WDd6f1FzvjMHo1cCSQ"; git push -q origin HEAD:refs/heads/claude/lab-old-beside-new 2>&1 | tail -2; git log --oneline -1
