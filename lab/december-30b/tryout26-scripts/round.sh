#!/bin/bash
# round <code> [crdtdir]: sync, show raw differences, then a second sync must be 0/0
S=$(dirname $(readlink -f $0)); f=$S/T/fwsync/$1/$1.fwdata; d=${2:-$S/A/projects}
cp $f $S/T/before.fwdata; $S/t.sh sync $d $1 $1 2>&1 | tail -6; python3 $S/fwdiff.py $S/T/before.fwdata $f; $S/t.sh sync $d $1 $1 2>&1 | tail -1
