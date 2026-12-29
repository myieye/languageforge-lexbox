#!/bin/bash
# two-processes.sh <folder with old.sqlite> <times>: two processes open develop's database for the first time and edit it at once,
# then a third compares it with a replay of the whole history
[ -d /root/.dotnet ] && export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet
export TZ=Europe/Vienna; cd ${NEW:-/home/user/wt/groundwork}
T="timeout 300 dotnet test --no-build backend/FwLite/LcmCrdt.Tests/LcmCrdt.Tests.csproj --filter FullyQualifiedName~OtherBuildTests --logger console;verbosity=detailed"
for i in $(seq 1 $2); do
  export DBDIR=$1/two-$i MODE=open; rm -rf $DBDIR; mkdir -p $DBDIR; cp $1/old.sqlite $DBDIR/shared.sqlite
  (SEED=$i NAME=a EDIT=1 COMPARE=0 $T > $DBDIR/a.txt 2>&1; echo "a exit $?" >> $DBDIR/exits) & sleep 0.$((i % 9))
  SEED=1$i NAME=b EDIT=1 COMPARE=0 $T > $DBDIR/b.txt 2>&1; echo "b exit $?" >> $DBDIR/exits; wait
  NAME=c EDIT=1 EDITS=0 $T > $DBDIR/c.txt 2>&1; echo "c exit $?" >> $DBDIR/exits
  echo "$i $(tr '\n' ' ' < $DBDIR/exits) $(grep -hE 'SEARCH|DAMAGED' $DBDIR/c.txt | tr '\n' ' ')"; grep -hA3 "Error Message" $DBDIR/[abc].txt | cut -c1-300
done
