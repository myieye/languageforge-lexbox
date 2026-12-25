#!/bin/bash
# start vite and the web host on own ports with own data
. /tmp/claude-0/-home-user/d8b712f2-56db-58d8-9eaa-ba47d4e268d4/scratchpad/env.sh
T=$S/tryout
export FwLite__DevAssetsPort=5391 Analytics__Enabled=false ASPNETCORE_ENVIRONMENT=Development FwLiteWeb__OpenBrowser=false \
 FwLiteWeb__LogFileName=$T/fw-lite-web.log LcmCrdt__ProjectPath=$T/crdt FwDataBridge__ProjectsFolder=$T/fw Auth__CacheFileName=$T/auth/msal.json
if [ "$1" = vite ]; then cd $W/frontend/viewer; exec node_modules/.bin/vite; fi
cd $W/backend/FwLite/FwLiteWeb; exec dotnet run --no-build --no-launch-profile -- --urls http://localhost:5390
