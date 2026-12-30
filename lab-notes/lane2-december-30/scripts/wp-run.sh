#!/bin/bash
# usage: wp-run.sh <log name> <filter>
cd /home/user/wt/wholeproject
SYNC_CHECKS_KEEP_WORKSPACES=${KEEP:-0} SYNC_CHECKS_SHOW_TEXT=1 /tmp/run/dn test backend/FwLite/SyncChecks/SyncChecks.csproj --no-build --filter "$2" --logger "console;verbosity=detailed" > /tmp/run/wp-$1.log 2>&1
grep -E "^  (Passed|Failed) |^Total| Findings:" /tmp/run/wp-$1.log | grep -v xUnit | cut -c1-1500
