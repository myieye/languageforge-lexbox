#!/bin/bash
# build.sh <what: h|s|api> <version...>: harness, speed lab or server, Release, one after the other
w=$1; shift
for v in "$@"; do D=$(readlink -f /home/user/wt/obn-$v)/backend; X=
 case $w in
 h) mkdir -p $D/FwLite/OldBesideNew; cp /tmp/run/obn/src/*.cs* $D/FwLite/OldBesideNew/; P=FwLite/OldBesideNew/OldBesideNew.csproj; X=-p:ObnVersion=$v;;
 s) mkdir -p $D/FwLite/SpeedLab; cp /tmp/run/speed29/backend/FwLite/SpeedLab/*.cs* $D/FwLite/SpeedLab/; P=FwLite/SpeedLab/SpeedLab.csproj; X="-p:SpeedVersion=$v -o /tmp/run/speed29/lab-$v";;
 api) P=LexBoxApi/LexBoxApi.csproj;;
 esac
 cd $D && /tmp/run/dn build $P -c Release -clp:ErrorsOnly -m:2 -nodeReuse:false $X > /tmp/run/obn/build-$w-$v.log 2>&1; r=$?; echo "$(date -u +%H:%M) $w $v exit $r" >> /tmp/run/obn/builds.txt
 grep -E "error" /tmp/run/obn/build-$w-$v.log | sort -u | sed 's/\[.*//' | head -8
done
