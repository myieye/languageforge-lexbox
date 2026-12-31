export S=/tmp/claude-0/-home-user/b12630ee-e1b6-5e8b-ae13-acce5c2ba764/scratchpad/r1 PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna Analytics__Enabled=false DOTNET_CLI_TELEMETRY_OPTOUT=1 TRYOUT_VERN=seh,ar,seh-Zxxx-x-audio
export TRYOUT_ROOT=$S/T PGC="Host=127.0.0.1;Port=5999;Username=postgres"
# t <old|new|dec|comb> args: that version's own code
t(){ local v=$1; shift; dotnet /home/user/wt/r1-$v/backend/FwLite/Tryout/bin/Debug/net11.0/Tryout.dll "$@" 2>&1 | tee -a ${TLOG:-/dev/null} | grep -v '^   at\|^---\|MorphType not impl\|End of inner' | cut -c1-500; }
