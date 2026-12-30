#!/bin/bash
# wp2-plant.sh <name> <file> <perl> <filter>: builds with a bug, copies, restores, runs
cd /home/user/wt/wholeproject; F=backend/FwLite/$2; B=backend/FwLite/SyncChecks
cp $F /tmp/run/plant.keep; perl -0pi -e "$3" $F; cmp -s $F /tmp/run/plant.keep && echo NOCHANGE
/tmp/run/dn build $B/SyncChecks.csproj 2>&1 | grep -E " error |rror\(s\)" | sort -u | cut -c1-200
rm -rf /tmp/run/wpbin/$1; mkdir -p /tmp/run/wpbin/$1; cp -r $B/bin/Debug/net11.0/. /tmp/run/wpbin/$1/
cp /tmp/run/plant.keep $F
cd $B; SYNC_CHECKS_SHOW_TEXT=1 DN_T=900 /tmp/run/dn test /tmp/run/wpbin/$1/SyncChecks.dll --filter "$4" --logger "console;verbosity=detailed" > /tmp/run/wp2-$1.log 2>&1
grep -E "^  (Passed|Failed) | Findings:" /tmp/run/wp2-$1.log | grep -v xUnit | cut -c1-300
rm -rf /tmp/run/wpbin/$1
