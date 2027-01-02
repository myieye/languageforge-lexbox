# an earlier run of another history still going in the folder that the next one starts in, as after "pkill loop.sh"
R=/tmp/claude-0/t3o$1; D=/home/user/wt/lab3/backend/FwLite/Tryout/bin/Debug/net11.0/Tryout.dll
export Analytics__Enabled=false PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna TRYOUT_ROOT=$R LAB_LOG=1
fresh() { rm -rf $R; mkdir -p $R/worlds; cp -r /tmp/claude-0/t3/media /tmp/claude-0/t3/templates $R/; cp -r /tmp/claude-0/t3/worlds/_template $R/worlds/; }
for i in $(seq 21 60); do fresh; dotnet $D lab random $((RANDOM%9000+1000)) 1 > /tmp/claude-0/t3o$1-$i.old 2>&1 & sleep $((4+RANDOM%10)); fresh; dotnet $D lab random 910 1 > /tmp/claude-0/t3o$1-$i.new 2>&1; wait; grep -q "NotSupported.*delete:Example" /tmp/claude-0/t3o$1-$i.new && exit; done
