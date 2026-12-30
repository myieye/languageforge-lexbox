#!/bin/bash
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna TRYOUT_ROOT=/scratch/t27/T TRYOUT_FW=/scratch/t27/T/fwsync
cd /home/user/wt/tryout27/backend/FwLite/Tryout; /tmp/run/dn 15m $(find bin -name Tryout.dll | head -1) "$@"
