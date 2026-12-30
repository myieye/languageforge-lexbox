#!/bin/bash
# usage: wp2-run.sh <log name> <filter>. Runs a copy of the build, so that building can go on. BUILD=1 builds first
R=/home/user/wt/wholeproject; B=$R/backend/FwLite/SyncChecks
export DN_T=${DN_T:-1500}
if [ -n "$BUILD" ]; then /tmp/run/dn build $B/SyncChecks.csproj 2>&1 | grep -E " error |rror\(s\)" | sort -u | head -20; fi
rm -rf /tmp/run/wpbin/$1; mkdir -p /tmp/run/wpbin/$1; cp -r $B/bin/Debug/net11.0/. /tmp/run/wpbin/$1/
cd $B
SYNC_CHECKS_SHOW_TEXT=1 /tmp/run/dn test /tmp/run/wpbin/$1/SyncChecks.dll --filter "$2" --logger "console;verbosity=detailed" > /tmp/run/wp2-$1.log 2>&1
grep -E "^  (Passed|Failed) |^Total| Findings:" /tmp/run/wp2-$1.log | grep -v xUnit | cut -c1-1500 > /tmp/run/wp2-$1.sum
rm -rf /tmp/run/wpbin/$1
