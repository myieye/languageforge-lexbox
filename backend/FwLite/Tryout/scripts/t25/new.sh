#!/bin/bash
# new.sh <world> : a team on the old build with one FieldWorks project
. $(dirname $0)/env.sh; W=$T/worlds/$1; rm -rf $W; mkdir -p $W/{A,B,srv}; export TRYOUT_FW=$W/fw
psql -h 127.0.0.1 -p 5449 -U postgres -qc 'DROP TABLE IF EXISTS crdt'
[ -f $T/srv.pid ] && kill $(cat $T/srv.pid) 2>/dev/null; sleep 1
setsid nohup dotnet $N/Tryout/bin/Debug/net11.0/Tryout.dll serve $URL "$PG" > $T/logs/srv.out 2>&1 & echo $! > $T/srv.pid; sleep 4
ot seed lab; nt world $1 labseed
$T/hs.sh $1 old
for d in A B; do ot join $W/$d $W/srv lab; ot http $W/$d lab $URL; done
