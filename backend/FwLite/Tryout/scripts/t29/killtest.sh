#!/bin/bash
# killtest.sh <ms...>: first start of the new app on a copy of A's old data, killed <ms> after the project is asked for
. $(dirname $0)/env.sh; W=$T/T/worlds/old1; V=$W/kill; q=http://localhost:5973/api/mini-lcm/Harmony/lab
for ms in "$@"; do rm -rf $V; mkdir -p $V; cp -r $W/Abak/projects $V/
 $T/app.sh D new T/worlds/old1/kill; (curl -s -m 30 $q/entries/count > /dev/null &) ; sleep $(python3 -c "print($ms/1000)"); kill -9 $(cat $T/D.pid); sleep .3
 s=$(python3 - $V/projects/lab.sqlite <<'P'
import sqlite3,sys
c=sqlite3.connect('file:'+sys.argv[1]+'?mode=ro',uri=True)
n=lambda t:c.execute(f'select count(*) from "{t}"').fetchone()[0]
print('mig',n('__EFMigrationsHistory'),'snap',n('Snapshots'),'entry',n('Entry'),'commits',n('Commits'))
P
)
 $T/app.sh D new T/worlds/old1/kill; r=$(curl -s -m 60 $q/entries/count); kill $(cat $T/D.pid); sleep 1.5; nt dump-crdt $V/projects lab $W/out/kill-$ms.json
 echo "$ms ms: killed at [$s], then $r entries; same as unkilled: $(cmp -s $W/out/kill-$ms.json $W/out/kill-99999.json && echo yes || echo NO)"; done
