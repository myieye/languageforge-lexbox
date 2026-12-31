#!/bin/bash
. $(dirname $0)/env.sh; [ -f $T/srv.pid ] && kill $(cat $T/srv.pid) 2>/dev/null; sleep 1
LAB_FW=$T/T/worlds/$1/fw/lab setsid nohup dotnet $N/Tryout/bin/Debug/net11.0/Tryout.dll serve $URL "$PG" >> $T/logs/srv.out 2>&1 & echo $! > $T/srv.pid; sleep 2
