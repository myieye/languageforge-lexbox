#!/bin/bash
# the big project, made with develop's build, 25,000 words and about 6,000 single edits over a year
cd $(dirname $0); . ./env.sh; W=$T/T/worlds/big; rm -rf $W; mkdir -p $W/{A,B,srv}; export TRYOUT_FW=$W/fw LAB_FW=$W/fw/lab
t(){ s=$(date +%s.%N); "$@" 2>&1 | grep -v '^   at' | tail -3 | cut -c1-400; echo "   $(python3 -c "import time;print(round(time.time()-$s,1))") s: ${*:1:9}"; }
psql -h 127.0.0.1 -p 5749 -U postgres -qc 'DROP TABLE IF EXISTS crdt'
setsid nohup dotnet $O/Tryout/bin/Debug/net11.0/Tryout.dll serve $URL "$PG" > logs/srv.out 2>&1 & echo $! > srv.pid
t ot seedhuge lab 25000
TRYOUT_DAYS_AGO=400 t ot sync $W/srv lab lab
t ot history $W/srv lab Ana 1 2000 390 250
TRYOUT_DAYS_AGO=249 t ot sync $W/srv lab lab
t ot history $W/srv lab Ben 2 2000 248 120
TRYOUT_DAYS_AGO=119 t ot sync $W/srv lab lab
t ot history $W/srv lab Ana 3 2000 118 3
TRYOUT_DAYS_AGO=2 t ot sync $W/srv lab lab
t ot http $W/srv lab $URL
ls -la $W/srv $W/fw/lab
for d in A B; do t ot join $W/$d/projects $W/srv lab; t ot http $W/$d/projects lab $URL; done
ls -la $W/A/projects; echo MADE
