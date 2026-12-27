#!/bin/bash
set -eu
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna Analytics__Enabled=false TRYOUT_ROOT=/tmp/claude-0/-home-user/bcb2d310-947f-583d-893b-0426bc596956/scratchpad/tryout
exec dotnet /home/user/wt-tryout2/backend/FwLite/Tryout/bin/Debug/net11.0/Tryout.dll lab "$@"
