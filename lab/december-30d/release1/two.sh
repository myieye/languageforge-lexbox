#!/bin/bash
# two.sh <world> <delay s>...: two processes open the same project for the first time, the second <delay> later; each with two windows
. $(dirname $0)/env.sh; W=$S/T/worlds/$1; shift; V=$W/two; H=/api/mini-lcm/Harmony/lab/entries/count
for d in "$@"; do rm -rf $V; cp -r $W/A $V; $S/app.sh 5995 new $V; $S/app.sh 5996 new $V
 g(){ t0=$(date +%s%N); r=$(curl -s -m 100 -w ' [%{http_code}]' http://localhost:$1$H | grep -aoE '^[0-9]+ .*|SQLite Error[^\n]{0,60}|\[[0-9]+\]$' | tr '\n' ' '); echo "   $2 after $(( ($(date +%s%N)-t0)/1000000 )) ms: $r"; }
 echo "second process $d s later:"; (g 5995 "first, window 1" & g 5995 "first, window 2" & (sleep $d; g 5996 "second, window 1" & g 5996 "second, window 2" & wait) & wait); g 5996 "second, again"
 grep -ohE "Failed to (reconcile|migrate)[a-z ]*|database is locked|Removed the lock[a-z ]*" logs/app5995.out logs/app5996.out 2>/dev/null | sort | uniq -c; for p in 5995 5996; do kill $(cat $S/app$p.pid); while kill -0 $(cat $S/app$p.pid) 2>/dev/null; do sleep .2; done; done
 python3 $S/raw.py $W/A/lab.sqlite $V/lab.sqlite | cut -c1-300 | tail -6; done
