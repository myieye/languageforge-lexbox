#!/bin/bash
# server.sh <version> <port> <database>: the real LexBoxApi of that version
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$2 TZ=Europe/Vienna Analytics__Enabled=false
export DbConfig__LexBoxConnectionString="Host=localhost;Port=5488;Username=postgres;Database=$3;Include Error Detail=true" DbConfig__DefaultSeedUserPassword=pass
cd /home/user/wt/obn-$1/backend/LexBoxApi; echo $$ > /tmp/run/obn/server-$2.pid; B=bin/Release/net11.0; exec dotnet exec --depsfile $B/LexBoxApi.deps.json --runtimeconfig $B/LexBoxApi.runtimeconfig.json $B/LexBoxApi.dll > /tmp/run/obn/server-$2.log 2>&1
