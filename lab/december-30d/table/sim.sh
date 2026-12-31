#!/bin/bash
# sim.sh <copy> <out> <timing> <part|-> [cases]
S=$(dirname $0)
export PATH=$S/bin:/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna SYNC_CHECKS_FULL_SIMULATION=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
mkdir -p $S/out/$2; export BOTH_SIDES_OUTPUT=$S/out/$2
[ "$4" != - ] && export BOTH_SIDES_PART=$4; [ -n "$5" ] && export BOTH_SIDES_CASES="$5"
cd $S/sim/$1 && timeout 3000 dotnet test SyncChecks.Simulator.dll --filter "FullyQualifiedName~SurveyOfPairs&DisplayName~timing: $3\)" --logger "console;verbosity=normal" > $S/out/$2/log.txt 2>&1
echo "$2 $(date +%T) $(grep -E '^ +(Passed|Failed) |No test' $S/out/$2/log.txt | cut -c1-160 | grep -oE 'Passed|Failed|No test|\[.*' | tr '\n' ' ') lines $(cat $S/out/$2/findings-*.tsv 2>/dev/null | wc -l)" >> $S/out/done.txt
