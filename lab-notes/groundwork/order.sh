#!/bin/bash
# order.sh <seed>: both orders of deployment, and a project that develop can't sync any more (#119). Every step is a process of FwHeadless.
[ -d /root/.dotnet ] && export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet
export TZ=Europe/Vienna SEED=$1; O=${OLD:-/home/user/wt/groundwork-old} N=${NEW:-/home/user/wt/groundwork} OUT=${RESULTS_FOLDER:-/tmp/x/ground/cross}
start() { export DIR=$OUT/order-$SEED-$1; rm -rf $DIR; mkdir -p $DIR; echo "# $1"; }
run() { b=$1; v=$2; shift 2; (cd $b; APPVERSION=$v PHASES="$*" timeout 300 dotnet test --no-build backend/Testing/Testing.csproj --filter FullyQualifiedName~CrossBuildTests --logger "console;verbosity=detailed" > $DIR/out.txt 2>&1; echo "  $([ $b = $O ] && echo develop || echo this) server, apps write version $v [$*] exit $?"; grep -A4 "Error Message" $DIR/out.txt | cut -c1-400); }
start apps-first;   run $O 2 init app app syncok; run $O 3 app app fw syncok app harmony; run $N 3 app syncok still check
start server-first; run $O 2 init app app syncok app; run $N 2 app syncok app fw syncok; run $N 3 app syncok still check; run $N 2 app syncok still check
start stuck;        run $O 2 init app app syncok listitem app syncfails fw app syncfails; run $N 2 syncok syncok noitems still check; run $O 2 app syncok still check
