#!/bin/bash
# disk.sh <world> <MB free after the copy...>: first start of release 1 on a nearly full disk, then with room
. $(dirname $0)/env.sh; W=$S/T/worlds/$1; shift; M=$S/T/full; mkdir -p $M
for f in "$@"; do mount -t tmpfs -o size=2g tmpfs $M; cp -r $W/A $M/p; used=$(du -sm $M | cut -f1); mount -o remount,size=$((used+f))m $M; df -m $M | tail -1 | awk '{printf "free %s MB: ",$4}'
 $S/app.sh 5995 new $M/p; q=http://localhost:5995/api/mini-lcm/Harmony/lab; t0=$(date +%s); r=$(curl -s -m 120 -w ' [%{http_code}]' $q/entries/count | tail -c 300 | tr '\n' ' '); echo "first: $(( $(date +%s)-t0 )) s ${r:0:300}; log: $(grep -ohE "disk I/O error|database or disk is full|No space left|disk is malformed|Failed to (reconcile|migrate)[a-z ]*" $S/logs/app5995.out | sort | uniq -c | tr '\n' ' ')"
 [ -n "$UI" ] && timeout 100 node $S/ui.mjs 5995 $S/full$f
 e=$(curl -s -m 60 -w ' [%{http_code}]' $q/entries/count | tail -c 60); echo "  again in the same run: ${e:0:80}"
 mount -o remount,size=2g $M; r=$(curl -s -m 100 $q/entries/count | tail -c 100); echo "  with room, without a restart: ${r:0:100}"
 kill $(cat $S/app5995.pid); while kill -0 $(cat $S/app5995.pid) 2>/dev/null; do sleep .2; done
 $S/app.sh 5995 new $M/p; r=$(curl -s -m 100 $q/entries/count| tail -c 100); kill $(cat $S/app5995.pid); while kill -0 $(cat $S/app5995.pid) 2>/dev/null; do sleep .2; done
 echo "  restart with room: $r, $(python3 $S/raw.py $W/A/lab.sqlite $M/p/lab.sqlite | cut -c1-300 | tail -8), version $(sqlite3 $M/p/lab.sqlite "select json_extract(Value,'\$.Version') from LocalState" 2>/dev/null)"; umount $M; done
