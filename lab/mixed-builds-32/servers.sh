#!/bin/bash
# servers.sh <ver> <port> <db>
. /tmp/run/m32/env.sh; export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:$2 Analytics__Enabled=false DbConfig__LexBoxConnectionString="Host=localhost;Port=5491;Username=postgres;Database=$3;Include Error Detail=true" DbConfig__DefaultSeedUserPassword=pass
cd /root/wt/m32-$1/backend/LexBoxApi; nohup setsid dotnet exec bin/Debug/net11.0/LexBoxApi.dll > /tmp/run/m32/server-$2.log 2>&1 & echo $! > /tmp/run/m32/server-$2.pid
