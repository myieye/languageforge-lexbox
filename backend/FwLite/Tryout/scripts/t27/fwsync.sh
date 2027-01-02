#!/bin/bash
# fwsync.sh <A|B> <code>: as FwHeadless does it: the server's own copy syncs with FieldWorks, the app exchanges with it
S=/scratch/t27; d=$S/srv$1
$S/t.sh crdtsync $S/$1/projects $2 $d $2 2>&1 | grep -v '^   at' | tail -n 2; $S/t.sh sync $d $2 $2 2>&1 | grep -v '^   at'| tail -n 3; $S/t.sh crdtsync $S/$1/projects $2 $d $2 2>&1 | grep -v '^   at' | tail -n 2
