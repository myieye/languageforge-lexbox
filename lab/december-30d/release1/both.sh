#!/bin/bash
# both.sh <old|dec>: the older app is running with the project open when release 1 opens (and rebuilds) it; both then edit
. $(dirname $0)/env.sh; o=$1; W=$S/T/worlds; src=$W/s29/A; [ $o = dec ] && src=$W/dec1/A; V=$W/both$o; rm -rf $V; cp -r $src $V
$S/app.sh 5990 $o $V; api=api/mini-lcm/Harmony/lab; curl -s localhost:5990/$api/entries/count; echo " old app has it open"
add(){ curl -s -m 60 -o /tmp/r1out -w '%{http_code}' -X POST "localhost:$1/api/test/lab/add-new-entry" -H 'content-type: application/json' -d "{\"id\":\"$(cat /proc/sys/kernel/random/uuid)\",\"lexemeForm\":{\"seh\":\"$2\"},\"senses\":[{\"id\":\"$(cat /proc/sys/kernel/random/uuid)\",\"gloss\":{\"en\":\"$2 gloss\"}}]}"; grep -aoE "SQLite Error[^\\\\]{0,80}" /tmp/r1out | head -1; id=$(curl -s "localhost:$1/$api/entries?count=9" | python3 -c "import json,sys;print(json.load(sys.stdin)[$3]['id'])"); curl -s -m 60 -o /dev/null -w ' %{http_code}\n' -X POST "localhost:$1/api/test/lab/set-entry-note?entryId=$id&ws=en&note=$2"; }
echo "old edits: $(add 5990 before 1)"; $S/app.sh 5995 new $V; (sleep 2.5; echo "old edits while the new one opens: $(add 5990 during 2)") & curl -s -m 100 localhost:5995/$api/entries/count; echo " new app opened"; wait %1 2>/dev/null; sleep 3
for i in 1 2; do echo "old edits afterwards: $(add 5990 oldafter$i 3)"; echo "new edits: $(add 5995 newafter$i 4)"; done
echo "old sees $(curl -s localhost:5990/$api/entries/count), new sees $(curl -s localhost:5995/$api/entries/count)"
for p in 5990 5995; do kill $(cat $S/app$p.pid); while kill -0 $(cat $S/app$p.pid) 2>/dev/null; do sleep .2; done; done
t new open $V lab; for w in before during oldafter1 newafter1 oldafter2 newafter2; do echo "$w: $(sqlite3 $V/lab.sqlite "select count(*) from Entry where LexemeForm like '%\"$w\"%'" 2>/dev/null || python3 -c "
import sqlite3;c=sqlite3.connect('$V/lab.sqlite');print('word',c.execute(\"select count(*) from Entry where json(LexemeForm) like '%$w%'\").fetchone()[0],'note',c.execute(\"select count(*) from Entry where json(Note) like '%$w%'\").fetchone()[0])")"; done
rm -rf $V.r; t new replay $V lab $V.r; python3 $S/raw2.py $V/lab.sqlite $V.r/lab.sqlite "and its replay"
