#!/bin/bash
# killtest.sh <ms...>: first start of the new app on a copy of A's old data, killed <ms> after the project is asked for
. $(dirname $0)/env.sh; W=$T/T/worlds/big; V=$W/kill; q=http://localhost:5973/api/mini-lcm/Harmony/lab
for ms in "$@"; do rm -rf $V; mkdir -p $V; cp -r $W/Abak/projects $V/
 $T/app.sh D new T/worlds/big/kill; (curl -s -m 30 $q/entries/count > /dev/null &) ; if [ $ms = 99999 ]; then t0=$(date +%s.%N); curl -s $q/entries/count >/dev/null; echo "opens in $(python3 -c "import time;print(round(time.time()-$t0,1))") s"; else sleep $(python3 -c "print($ms/1000)"); fi; kill -9 $(cat $T/D.pid); sleep .3
 s=$(python3 - $V/projects/lab.sqlite <<'P'
import sqlite3,sys
c=sqlite3.connect('file:'+sys.argv[1]+'?mode=ro',uri=True)
n=lambda t:c.execute(f'select count(*) from "{t}"').fetchone()[0]
print('mig',n('__EFMigrationsHistory'),'snap',n("Snapshots"),'entry',n('Entry'),'wal',__import__('os').path.getsize(sys.argv[1]+'-wal') if __import__('os').path.exists(sys.argv[1]+'-wal') else 0,'commits',n('Commits'))
P
)
 $T/app.sh D new T/worlds/big/kill; r=$(curl -s -m 60 $q/entries/count); kill $(cat $T/D.pid); sleep 1.5; nt dump-crdt $V/projects lab $W/out/kill-$ms.json
 echo "$ms ms: killed at [$s], then $r entries; same as unkilled: $(cmp -s $W/out/kill-$ms.json $W/out/kill-99999.json && echo yes || echo NO)"; done
