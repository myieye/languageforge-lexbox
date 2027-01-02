#!/bin/bash
# run.sh <log> <commits...>: replays them in one dn slot
cd /tmp/run/r2/bin2; log=$1; shift; f=""
for c in "$@"; do f="$f${f:+|}DisplayName~after: \"$c"; done
SYNC_CHECKS_FULL_HISTORY=1 SYNC_CHECKS_SHOW_OBJECTS=1 DN_LIMIT=3000 /tmp/run/dn test SyncChecks.dll --filter "$f" --logger "console;verbosity=detailed" > $log 2>&1
echo "END $(date -u)" >> $log
