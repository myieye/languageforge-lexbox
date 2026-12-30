#!/bin/bash
set -eu
T=/tmp/claude-0/-home-user/bcb2d310-947f-583d-893b-0426bc596956/scratchpad/tryout; W=/home/user/wt-tryout2
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna
export FwLite__DevAssetsPort=5491 Analytics__Enabled=false ASPNETCORE_ENVIRONMENT=Development FwLiteWeb__OpenBrowser=false \
 FwLiteWeb__LogFileName=$T/fw-lite-web.log LcmCrdt__ProjectPath=$T/worlds/ui/A FwDataBridge__ProjectsFolder=$T/worlds/ui/fw Auth__CacheFileName=$T/auth/msal.json
if [ "$1" = vite ]; then cd $W/frontend/viewer; exec node_modules/.bin/vite; fi
cd $W/backend/FwLite/FwLiteWeb; exec dotnet run --no-build --no-launch-profile -- --urls http://localhost:5490
