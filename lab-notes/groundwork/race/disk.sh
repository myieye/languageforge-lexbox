# The first sync of develop's projects with this build, on a disk that is full: disk.sh TREE FREE_MB
set -eu
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna
M=$(mktemp -d ${WORK:-/tmp/race}/disk-XXXX); used=$(du -sm ${WORK:-/tmp/race}/tpl-gw-dev/data | cut -f1)
mount -t tmpfs -o size=$((used+$2))m x $M; cp -r ${WORK:-/tmp/race}/tpl-gw-dev/data $M/data; X=$(mktemp -d ${WORK:-/tmp/race}/xdg-XXXX)
P="dotnet ${TREES:-..}/$1/backend/Race/bin/Debug/net11.0/Testing.dll run $M/data queue"
echo "## $1 used=$used free=$2"
XDG_DATA_HOME=$X timeout 300 $P 2>&1 | grep -E "^(R|C|Unh)" | cut -c1-330 | sort | uniq -c || true
df -m $M | tail -1; echo "-- room again"; mount -o remount,size=2000m $M
XDG_DATA_HOME=$X timeout 300 $P 2>&1 | grep -E "^(R|C|Unh)" | cut -c1-330 | sort | uniq -c || true
umount $M; rm -rf $X; rmdir $M
