#!/bin/bash
# mk.sh <world> <old|dec> <seed|seed29> [bulk count]: a project made by that version; A has unsent edits and what an offline colleague changed at the same time
. $(dirname $0)/env.sh; W=$S/T/worlds/$1; v=$2; rm -rf $W; mkdir -p $W/{srv,A,B}; export TRYOUT_FW=$W/fw
t old $3 lab >/dev/null; t $v sync $W/srv lab lab; [ -n "$4" ] && t $v bulk $W/srv lab $4
for d in A B; do t $v join $W/$d $W/srv lab >/dev/null; t $v crdtsync $W/$d lab $W/srv lab; done
t $v fill $W/A lab; t $v edits $W/A lab 11 100 "a"; t $v edits $W/B lab 12 100 "b"
t $v crdtsync $W/A lab $W/srv lab; t $v crdtsync $W/B lab $W/srv lab; t $v crdtsync $W/A lab $W/srv lab # both edited the same words offline
t $v edits $W/A lab 13 60 "u" # not sent
python3 $S/raw.py $W/A/lab.sqlite; t $v dump-crdt $W/A lab $W/A.old.json; ls -la $W/A/lab.sqlite*
