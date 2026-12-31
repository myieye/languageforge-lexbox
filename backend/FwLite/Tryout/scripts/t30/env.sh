export T=/tmp/t30 TRYOUT_ROOT=/tmp/t30/T PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna Analytics__Enabled=false DOTNET_CLI_TELEMETRY_OPTOUT=1 PG="Host=127.0.0.1;Port=5949;Username=postgres" URL=http://127.0.0.1:5948 TRYOUT_VERN=seh,ar,seh-Zxxx-x-audio
N=/root/wt/tryout30/backend/FwLite; O=/nonexistent/backend/FwLite
nt(){ dotnet $N/Tryout/bin/Debug/net11.0/Tryout.dll "$@"; }
ot(){ dotnet $O/Tryout/bin/Debug/net11.0/Tryout.dll "$@"; }
export LAB_MEDIA_URL=$URL
