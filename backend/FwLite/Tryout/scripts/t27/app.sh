#!/bin/bash
# app.sh <worktree> <port> <viteport> <datadir>
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$2 FwLite__DevAssetsPort=$3 LcmCrdt__ProjectPath=$4/projects FwDataBridge__ProjectsFolder=$4/fw FwLiteWeb__OpenBrowser=false Analytics__Enabled=false FwLiteWeb__LogFileName=$4/fw-lite-web.log Auth__CacheFileName=$4/msal.json ${5:-X=1}
mkdir -p $4/projects $4/fw; cd $1/backend/FwLite/FwLiteWeb/bin/Debug/net11.0/linux-x64
exec dotnet FwLiteWeb.dll --contentRoot $1/backend/FwLite/FwLiteWeb </dev/null >$4/web.log 2>&1
