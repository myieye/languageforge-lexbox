#!/bin/bash
# fw.sh <file of edits>: FieldWorks edits, then a sync of it with the server's own copy, as FwHeadless does
. $(dirname $0)/env.sh; W=$TRYOUT_ROOT/worlds/hour; export TRYOUT_FW=$W/fw
grep -q '|' $1 && nt world hour fw all $1 2>&1 | grep -v '^   at'
{ nt http $W/srv lab $URL; nt hour hour sync; nt http $W/srv lab $URL; } 2>&1 | grep -v '^   at' | cut -c1-400
