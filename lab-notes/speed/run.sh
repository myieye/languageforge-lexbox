#!/bin/bash
# run.sh <dev|ours> <folder> <phases...>
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna
S=$SPEED
export TEMPLATES=${TEMPLATES:-/root/.nuget/packages/sil.lcmodel/11.0.0-beta0184/contentFiles/Templates}
b=$1; shift; cd $S/$b && exec dotnet SpeedLab.dll "$@"
