export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna
for t in gw-dev gw-p324 gw-set b24fg; do
 D=${WORK:-/tmp/race}/tpl-$t; rm -rf $D; mkdir -p $D/data; X=$(mktemp -d ${WORK:-/tmp/race}/xdg-XXXX)
 XDG_DATA_HOME=$X timeout 500 dotnet ${TREES:-..}/$t/backend/Race/bin/Debug/net11.0/Testing.dll prep $D/data 6 40 > $D/log 2>&1; echo "$t $?"; tail -n 7 $D/log | cut -c1-250; rm -rf $X
done
