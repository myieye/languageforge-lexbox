#!/bin/bash
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna TRYOUT_ROOT=/tmp/claude-0/-home-user/cd34954e-63ab-58cf-8362-b1ec21d20617/scratchpad/t26/T TRYOUT_FW=/tmp/claude-0/-home-user/cd34954e-63ab-58cf-8362-b1ec21d20617/scratchpad/t26/T/fwsync
cd /home/user/wt/tryout26/backend/FwLite/Tryout; /tmp/run/dn $(find bin -name Tryout.dll | head -1) "$@"
