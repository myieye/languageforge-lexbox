#!/bin/bash
# the stand-in for Lexbox on 6148
. $(dirname $0)/env.sh; [ -f $H/srv.pid ] && kill $(cat $H/srv.pid) 2>/dev/null; sleep 1; export LAB_FW=$TRYOUT_ROOT/worlds/hour/fw/lab
setsid nohup dotnet $H/tryout/Tryout.dll serve $URL "Host=127.0.0.1;Port=6149;Username=postgres" > $H/logs/srv.out 2>&1 & echo $! > $H/srv.pid
