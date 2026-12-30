#!/bin/bash
# fresh world and both apps
cd /tmp/claude-0/t3; for d in A B; do [ -f app$d.pid ] && kill $(cat app$d.pid) 2>/dev/null; done; sleep 2
[ "$1" = keep ] || ./lab.sh world ui create
for x in "A 5490" "B 5590"; do set -- $x; setsid ./app.sh $1 $2 > app$1.log 2>&1 & echo $! > app$1.pid; done
for p in 5490 5590; do until curl -sf localhost:$p/api/mini-lcm/Harmony/lab/entries >/dev/null; do sleep 1; done; done; echo ready
