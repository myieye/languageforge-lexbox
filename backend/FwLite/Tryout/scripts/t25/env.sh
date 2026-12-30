export T=/scratch/t25 TRYOUT_ROOT=/scratch/t25 PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna Analytics__Enabled=false PG="Host=127.0.0.1;Port=5449;Username=postgres" URL=http://127.0.0.1:5891
N=/home/user/wt/tryout25/backend/FwLite; O=/home/user/wt/tryout25old/backend/FwLite
nt(){ dotnet $N/Tryout/bin/Debug/net11.0/Tryout.dll "$@"; }
ot(){ dotnet $O/Tryout/bin/Debug/net11.0/Tryout.dll "$@"; }
