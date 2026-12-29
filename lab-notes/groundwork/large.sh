#!/bin/bash
# large.sh <old|new> <folder> <phases>: phases of LargeProjectTests with one build, in a process of its own.
# LIMIT=2400 (MB) and GC=1 (server GC) run it like FwHeadless in its container. Needs lexbox.py <PORT> <folder>/lexbox
[ -d /root/.dotnet ] && export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet
export TZ=Europe/Vienna BUILD=$1 DIR=$2 PHASES="$3" DOTNET_gcServer=${GC:-0}
[ $1 = old ] && cd ${OLD:-/home/user/wt/groundwork-old} || cd ${NEW:-/home/user/wt/groundwork}
if [ -n "$LIMIT" ]; then
  c=/sys/fs/cgroup/memory/fwhtest; mkdir -p $c; echo $((LIMIT << 20)) > $c/memory.limit_in_bytes; echo 0 > $c/memory.max_usage_in_bytes 2>/dev/null
  wrap="env DOTNET_GCHeapHardLimit=$(printf %x $(((LIMIT << 20) * 3 / 4)))"
fi
# dotnet test starts other processes that shouldn't count, so only the test host is put into the limited group
timeout ${TIME:-1500} $wrap dotnet test --no-build backend/Testing/Testing.csproj --filter FullyQualifiedName~LargeProjectTests --logger "console;verbosity=detailed" > $DIR/out.txt 2>&1 &
p=$!
if [ -n "$LIMIT" ]; then until h=$(for x in $(pgrep -f testhost); do grep -qz "^DIR=$DIR$" /proc/$x/environ 2>/dev/null && tr '\0' '\n' < /proc/$x/environ | grep -q "^BUILD=$1$" && echo $x; done | head -1) && [ -n "$h" ] || ! kill -0 $p 2>/dev/null; do sleep .02; done; echo $h > $c/cgroup.procs; fi
wait $p; code=$?
[ $code = 0 ] || { echo "exit $code"; grep -A8 'Error Message' $DIR/out.txt | cut -c1-600; }
[ -n "$LIMIT" ] && echo "limit hit $(cat $c/memory.failcnt) times, $(grep oom_kill $c/memory.oom_control | tail -1)" >> $DIR/log.txt
tail -n ${TAIL:-8} $DIR/log.txt
