R=/tmp/claude-0/t3r$1; rm -rf $R; mkdir -p $R/worlds; cp -r /tmp/claude-0/t3/media /tmp/claude-0/t3/templates $R/; cp -r /tmp/claude-0/t3/worlds/_template $R/worlds/
export TRYOUT_ROOT=$R Analytics__Enabled=false PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna
for i in $(seq 1 $2); do dotnet /home/user/wt/lab3/backend/FwLite/Tryout/bin/Debug/net11.0/Tryout.dll lab random ${3:-$((RANDOM%9000+1000))} 1; done > $R/out 2>&1
