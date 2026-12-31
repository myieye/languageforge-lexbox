export T=/tmp/claude-0/-home-user/53a7f984-95af-5aa4-be44-c025e5e764d5/scratchpad/t32 TRYOUT_ROOT=/tmp/claude-0/-home-user/53a7f984-95af-5aa4-be44-c025e5e764d5/scratchpad/t32/T PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna Analytics__Enabled=false DOTNET_CLI_TELEMETRY_OPTOUT=1 PG="Host=127.0.0.1;Port=5979;Username=postgres" URL=http://127.0.0.1:5978 TRYOUT_VERN=seh,ar,seh-Zxxx-x-audio
N=/home/user/wt/tryout32/backend/FwLite; O=/home/user/wt/tryout-old/backend/FwLite
nt(){ dotnet $N/Tryout/bin/Debug/net11.0/Tryout.dll "$@"; }
ot(){ dotnet $O/Tryout/bin/Debug/net11.0/Tryout.dll "$@"; }
