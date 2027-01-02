#!/bin/bash
# new.sh <world> [new|old]: a fresh team with seed29
. $(dirname $0)/env.sh; W=$T/T/worlds/$1; rm -rf $W; mkdir -p $W/{A,B,srv}/projects $W/srv; export TRYOUT_FW=$W/fw
psql -h 127.0.0.1 -p 5949 -U postgres -qc 'DROP TABLE IF EXISTS crdt'
[ -f $T/srv.pid ] && kill $(cat $T/srv.pid) 2>/dev/null; sleep 1
export LAB_FW=$TRYOUT_FW/lab; setsid nohup dotnet $N/Tryout/bin/Debug/net11.0/Tryout.dll serve $URL "$PG" > $T/logs/srv.out 2>&1 & echo $! > $T/srv.pid; sleep 3
nt ${SEED:-seed29} lab 2>&1 | tail -1; $T/hs.sh $1 ${2:-new}
for d in ${DEVS:-A B C}; do [ $d != A ] && export JOIN_ROLE=Editor; if [ "$2" = old ]; then ot join $W/$d/projects $W/srv lab; ot http $W/$d/projects lab $URL; else nt join $W/$d/projects $W/srv lab; nt http $W/$d/projects lab $URL; fi; done
