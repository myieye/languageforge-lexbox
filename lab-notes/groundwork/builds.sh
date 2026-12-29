#!/bin/bash
# builds.sh <seed> <ops>: develop makes a database; this build, develop, this build open and edit it in turn
[ -d /root/.dotnet ] && export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet
export TZ=Europe/Vienna
OLD=${OLD:-/home/user/wt/groundwork-old} NEW=${NEW:-/home/user/wt/groundwork}
export DBDIR=${RESULTS_FOLDER:-/tmp/x/ground}/builds/$1 SEED=$1 OPS=$2; rm -rf $DBDIR; mkdir -p $DBDIR
run() { b=$1; shift; (cd $b; env "$@" timeout 900 dotnet test --no-build backend/FwLite/LcmCrdt.Tests/LcmCrdt.Tests.csproj --filter "FullyQualifiedName~OtherBuildTests" --logger "console;verbosity=detailed" > $DBDIR/log.txt 2>&1; code=$?; echo "$* exit $code $(grep -E 'DAMAGED|OPENED|SEARCH|STALE' $DBDIR/log.txt | tr '\n' ' ')"; [ $code = 0 ] || grep -A12 'Error Message' $DBDIR/log.txt | cut -c1-500); }
same() { for e in state tables; do if diff -q <(grep -v '^//' $DBDIR/$1.$e) <(grep -v '^//' $DBDIR/$2.$e) >/dev/null; then echo "  $1 = $2 ($e, $(wc -l < $DBDIR/$1.$e) lines)"; else echo "  DIFFERENT $e: $1 $2: $(diff <(grep -v '^//' $DBDIR/$1.$e) <(grep -v '^//' $DBDIR/$2.$e) | grep -c '^[<>]') lines"; fi; done; }
run $OLD MODE=make NAME=1-old; run $NEW MODE=open NAME=2-new EDIT=1; run $OLD MODE=open NAME=3-old EDIT=1; run $NEW MODE=open NAME=4-new EDIT=1; run $NEW MODE=open NAME=5-new
same 1-old 2-new; same 2-new-edited 3-old; same 3-old-edited 4-new; same 4-new-edited 5-new
head -qn1 $DBDIR/*.tables
