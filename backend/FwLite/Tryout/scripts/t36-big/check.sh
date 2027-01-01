#!/bin/bash
# check.sh <world>: server against FieldWorks and a full replay, and every table of each device against the server's
. $(dirname $0)/env.sh; cd $T; W=$T/T/worlds/$1; export TRYOUT_FW=$W/fw; o=$W/out; mkdir -p $o
[ -z "$DEV_ONLY" ] && { nt dump-crdt $W/srv lab $o/crdt.json & nt dump-fw lab $o/fw.json & wait; nt replay $W/srv lab $o/replay; nt dump-crdt $o/replay lab $o/replay.json; python3 $T/sides.py $o lab; }
mkdir -p $W/srvl; ln -sfn $W/srv $W/srvl/projects
for d in ${2:-A B}; do echo "== $d"; python3 cmp.py $W/srvl $W/$d; done
