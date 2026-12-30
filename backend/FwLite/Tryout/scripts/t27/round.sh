#!/bin/bash
# round <A|B> <code>
S=/scratch/t27; f=$S/T/fwsync/$2/$2.fwdata; o=$S/out-$2; mkdir -p $o; cp $f $S/T/before-$2.fwdata
$S/fwsync.sh $1 $2; $S/t.sh round $S/srv$1 $2 $2 $o 2>&1 | grep -v '^   at' | tail -n 8
python3 $S/fwdiff.py $S/T/before-$2.fwdata $f > $o/fwdiff.txt; python3 $S/sides.py $o $2

$S/t.sh crdtsync $S/$1/projects $2 $S/srv$1 $2 | tail -n 1; $S/t.sh dump-crdt $S/$1/projects $2 $o/app.json; python3 - $o <<"P"
import json,sys
a,b=[json.load(open(sys.argv[1]+"/"+n+".json")) for n in("app","crdt")]
print("app vs server:", "same" if a==b else "DIFFERENT")
P
