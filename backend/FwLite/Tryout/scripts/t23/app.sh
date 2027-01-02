#!/bin/bash
# app.sh <A|B> <port>
. /scratch/t23/env.sh; W=/scratch/t23/worlds/ui
export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$2 FwLite__DevAssetsPort=5770 FwLiteWeb__OpenBrowser=false LcmCrdt__ProjectPath=$W/$1 FwDataBridge__ProjectsFolder=$W/fwcopy$1 FwLiteWeb__LogFileName=/scratch/t23/logs/$1.txt Auth__CacheFileName=/scratch/t23/auth/$1.json FwLite__OfferMergingInCrdtProjects=true
mkdir -p $W/fwcopy$1
cd /home/user/wt/tryout23/backend/FwLite/FwLiteWeb; exec dotnet bin/Debug/net11.0/linux-x64/FwLiteWeb.dll > /scratch/t23/logs/$1.out 2>&1
