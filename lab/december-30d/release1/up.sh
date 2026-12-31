#!/bin/bash
# up.sh <world> <new version> [dir A]: opens a copy with the new version and compares every row
. $(dirname $0)/env.sh; W=$S/T/worlds/$1; d=${3:-A}; rm -rf $W/$d.$2; cp -r $W/$d $W/$d.$2; t $2 open $W/$d.$2 lab; python3 $S/raw.py $W/$d/lab.sqlite $W/$d.$2/lab.sqlite
t $2 dump-crdt $W/$d.$2 lab $W/$d.$2.json; [ -f $W/$d.old.json ] && python3 $S/jd.py $W/$d.old.json $W/$d.$2.json
