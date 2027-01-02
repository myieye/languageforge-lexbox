#!/bin/bash
# up.sh A|B : start and wait. down.sh kills
S=/scratch/t23; d=$1; p=$([ $d = A ] && echo 5750 || echo 5760)
setsid nohup $S/app.sh $d $p >/dev/null 2>&1 & echo $! > $S/$d.pid
for i in $(seq 60); do curl -s -o /dev/null http://localhost:$p/api/mini-lcm/Harmony/lab/entries?count=1 && exit 0; sleep .5; done; echo "$d did not start"; tail -5 $S/logs/$d.out
