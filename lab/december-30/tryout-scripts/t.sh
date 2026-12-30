#!/bin/bash
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna TRYOUT_ROOT=/tmp/claude-0/-home-user/91f8fe9b-3cb6-5bca-a69a-5615918290ae/scratchpad/t25/T TRYOUT_FW=/tmp/claude-0/-home-user/91f8fe9b-3cb6-5bca-a69a-5615918290ae/scratchpad/t25/T/fwsync
cd /home/user/wt/tryout25/backend/FwLite/Tryout; exec dotnet $(find bin -name Tryout.dll | head -1) "$@"
