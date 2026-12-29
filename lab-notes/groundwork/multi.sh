# multi.sh <label> <n projects> : env MERGE, LIMIT, DELAY
# needs $D/base and $D/base-lexbox: the projects and lexbox folders that large.sh left after "make sync history sync"
D=${D:-/tmp/x/rev/large}; L=$(cd "$(dirname "$0")" && pwd)
rm -rf $D/projects $D/lexbox; mkdir -p $D/projects $D/lexbox; ids=""
for i in $(seq 1 $2); do id=00000000-0000-0000-0000-0000000000a$i; ids="$ids $id"
 s=$D/base/test-00000000-0000-0000-0000-0000000000a1; t=$D/projects/test-$id; mkdir $t
 if [ $i = 1 ] || [ -n "$ALLFW" ]; then cp -a $s/. $t/; else cp -a $s/crdt.sqlite* $t/; fi
 cp $D/base-lexbox/00000000-0000-0000-0000-0000000000a1.jsonl $D/lexbox/$id.jsonl
 python3 - $t/crdt.sqlite $id <<'P'
import sqlite3,sys
c=sqlite3.connect(sys.argv[1]); c.execute("UPDATE ProjectData SET Id=?",(sys.argv[2].upper(),)); print(c.execute("DELETE FROM LocalState WHERE Key='harmony:modelVersions'").rowcount,end=' '); c.commit(); c.execute("PRAGMA wal_checkpoint(TRUNCATE)"); c.close()
P
done
sync; python3 $L/lexbox.py 5099 $D/lexbox > $D/lexbox.log 2>&1 & lp=$!
sleep 1; echo "-- $1" >> $D/log.txt
export PROJECTS="${ids# }" PORT=5099 NEW=${NEW:-/home/user/wt/groundwork} GC=1 LIMIT=${LIMIT:-2400} TIME=600 TAIL=0
bash $L/large.sh new $D ${PHASE:-all}; kill $lp; sed -n "/^-- $1\$/,\$p" $D/log.txt | cut -c1-330
