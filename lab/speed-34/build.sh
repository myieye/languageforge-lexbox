#!/bin/bash
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna
for x in "dev r34-dev" "new reader34"; do set -- $x; R=/root/wt/$2; O=/tmp/run/r34; V=; [ $1 = new ] && V=-p:SpeedVersion=new
 [ "$ONLYV" ] && [ $ONLYV != $1 ] && continue
 [ "$NOLAB" ] || { cd $R/backend/FwLite/SpeedLab; dotnet publish -c Release $V -o $O/lab-$1 -clp:ErrorsOnly --nologo; echo "$1 lab $?"; }
 cd $R/frontend/viewer; pnpm run build > $O/viewer-$1.log 2>&1; echo "$1 viewer $?"
 cd $R/backend/FwLite/FwLiteWeb; dotnet publish FwLiteWeb.csproj -c Release -o $O/app-$1 -clp:ErrorsOnly --nologo; echo "$1 web $?"; date
done
