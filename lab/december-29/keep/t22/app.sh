#!/bin/bash
# app.sh <A|B> <port>
. /tmp/claude-0/-home-user/b79e1262-c717-5fd2-a2d8-4223995ea084/scratchpad/t22/env.sh; W=/tmp/claude-0/-home-user/b79e1262-c717-5fd2-a2d8-4223995ea084/scratchpad/t22/worlds/ui
export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$2 FwLite__DevAssetsPort=5670 FwLiteWeb__OpenBrowser=false LcmCrdt__ProjectPath=$W/$1 FwDataBridge__ProjectsFolder=$W/fwcopy$1 FwLiteWeb__LogFileName=/tmp/claude-0/-home-user/b79e1262-c717-5fd2-a2d8-4223995ea084/scratchpad/t22/logs/$1.txt Auth__CacheFileName=/tmp/claude-0/-home-user/b79e1262-c717-5fd2-a2d8-4223995ea084/scratchpad/t22/auth/$1.json FwLite__OfferMergingInCrdtProjects=true
mkdir -p $W/fwcopy$1
cd /home/user/wt/tryout/backend/FwLite/FwLiteWeb; exec dotnet bin/Debug/net11.0/linux-x64/FwLiteWeb.dll > /tmp/claude-0/-home-user/b79e1262-c717-5fd2-a2d8-4223995ea084/scratchpad/t22/logs/$1.out 2>&1
