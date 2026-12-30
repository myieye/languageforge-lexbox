#!/bin/bash
# build.sh: both builds in Release into $S/speed/{dev,ours}
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna DOTNET_CLI_TELEMETRY_OPTOUT=1
S=$SPEED_PARENT
for b in ${@:-dev ours}; do
 R=/home/user/wt/speed; [ $b = dev ] && { R=/home/user/wt/speed-dev; mkdir -p $R/backend/FwLite/SpeedLab; cp /home/user/wt/speed/backend/FwLite/SpeedLab/*.cs* $R/backend/FwLite/SpeedLab/; }
 cd $R && $S/lock.sh dotnet build backend/FwLite/SpeedLab/SpeedLab.csproj -c Release -o $S/speed/$b -p:UseSharedCompilation=false -nodeReuse:false -clp:ErrorsOnly -v q > $S/speed/build-$b.log 2>&1; echo $b $?
done
