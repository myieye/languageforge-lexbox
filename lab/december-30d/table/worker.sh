#!/bin/bash
# worker.sh <copy>: takes one job after the other from the file jobs
S=$(dirname $0); while true; do
 j=$(flock $S/jobs.lock bash -c "head -1 $S/jobs; sed -i 1d $S/jobs"); [ -z "$j" ] && break
 eval "$S/sim.sh $1 $j"; done; echo "WORKER $1 DONE $(date +%T)" >> $S/out/done.txt
