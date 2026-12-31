#!/bin/bash
# check.sh <world>: server against FieldWorks, against a full replay, and against each device
. $(dirname $0)/env.sh; W=$T/T/worlds/$1; export TRYOUT_FW=$W/fw; o=$W/out; mkdir -p $o
nt dump-crdt $W/srv lab $o/crdt.json; nt dump-fw lab $o/fw.json; nt replay $W/srv lab $o/replay; nt dump-crdt $o/replay lab $o/replay.json
python3 $T/sides.py $o lab
for d in ${2:-A B}; do nt dump-crdt $W/$d/projects lab $o/$d.json; python3 - $o $d <<'P'
import json,sys
a,b=[json.load(open(sys.argv[1]+"/"+n+".json")) for n in(sys.argv[2],"crdt")]
print(sys.argv[2],"same as server" if a==b else "DIFFERENT from server: "+str([k for k in a if a[k]!=b.get(k)]))
P
done
