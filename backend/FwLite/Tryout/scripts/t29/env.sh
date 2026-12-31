export T=/tmp/claude-0/-home-user/b12630ee-e1b6-5e8b-ae13-acce5c2ba764/scratchpad/t29 TRYOUT_ROOT=/tmp/claude-0/-home-user/b12630ee-e1b6-5e8b-ae13-acce5c2ba764/scratchpad/t29/T PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna Analytics__Enabled=false DOTNET_CLI_TELEMETRY_OPTOUT=1 PG="Host=127.0.0.1;Port=5979;Username=postgres" URL=http://127.0.0.1:5978 TRYOUT_VERN=seh,ar,seh-Zxxx-x-audio
N=/home/user/wt/tryout/backend/FwLite; O=/home/user/wt/tryout-old/backend/FwLite
nt(){ dotnet $N/Tryout/bin/Debug/net11.0/Tryout.dll "$@"; }
ot(){ dotnet $O/Tryout/bin/Debug/net11.0/Tryout.dll "$@"; }
