#!/bin/bash
# app.sh <device A|B> <port>
D=/tmp/claude-0/t3; W=$D/worlds/ui
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$2 FwLite__DevAssetsPort=5491 FwLiteWeb__OpenBrowser=false Analytics__Enabled=false LcmCrdt__ProjectPath=$W/$1 FwDataBridge__ProjectsFolder=${FW:-$W/fwcopy$1} FwLiteWeb__LogFileName=$D/log$1.txt Auth__CacheFileName=$D/auth/$1.json FwLite__OfferMergingInCrdtProjects=true
mkdir -p $W/fwcopy$1
cd /home/user/wt/lab3/backend/FwLite/FwLiteWeb; exec dotnet bin/Debug/net11.0/linux-x64/FwLiteWeb.dll
