#!/bin/bash
# kill.sh <world> <version> <port> <ms[,ms2]...>: the first start of the real app after the update, killed <ms> after the project is asked for (and the second start <ms2> after), then opened; compared with the data before and with an update that nobody killed
. $(dirname $0)/env.sh; W=$S/T/worlds/$1; v=$2; p=$3; shift 3; q=http://localhost:$p/api/mini-lcm/Harmony/lab; V=$W/kill$p
st(){ python3 - $V/lab.sqlite <<'P'
import sqlite3,sys,os
f=sys.argv[1]; c=sqlite3.connect('file:'+f+'?mode=ro',uri=True)
def n(q):
    try: return c.execute(q).fetchone()[0]
    except Exception as e: return str(e)[:30]
print('mig',n('select count(*) from __EFMigrationsHistory'),'lock',n('select count(*) from __EFMigrationsLock'),'version',n("select json_extract(Value,'$.Version') from LocalState where Key='harmony:modelVersions'"),'snap',n('select count(*) from Snapshots'),'wal',os.path.getsize(f+'-wal') if os.path.exists(f+'-wal') else 0)
P
}
for m in "$@"; do rm -rf $V; cp -r $W/A $V; l=""
 for ms in ${m//,/ }; do $S/app.sh $p $v $V; (curl -s -m 60 $q/entries/count > /dev/null &); sleep $(python3 -c "print($ms/1000)"); kill -9 $(cat $S/app$p.pid); sleep .15; l="$l[$ms: $(st)] "; done
 $S/app.sh $p $v $V; t0=$(date +%s%N); r=$(curl -s -m 100 $q/entries/count); t1=$(( ($(date +%s%N)-t0)/1000000 )); kill $(cat $S/app$p.pid); while kill -0 $(cat $S/app$p.pid) 2>/dev/null; do sleep .1; done
 x=$(python3 $S/raw.py ${REF:-$W/A}/lab.sqlite $V/lab.sqlite | tail -40); echo "$x" | grep -q ^SAME && x=SAME; echo "$m $l then $r words in $t1 ms, $(st): $x"; done
