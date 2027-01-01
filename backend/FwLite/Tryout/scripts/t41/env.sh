export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna DOTNET_CLI_TELEMETRY_OPTOUT=1 Analytics__Enabled=false
export R=/home/user/wt/hour/backend/FwLite H=/tmp/run/h41 TRYOUT_ROOT=/tmp/run/h41/T URL=http://127.0.0.1:6148 TRYOUT_VERN=seh,ar,seh-Zxxx-x-audio
export LAB_MEDIA_URL=$URL
nt(){ dotnet $H/tryout/Tryout.dll "$@"; }
