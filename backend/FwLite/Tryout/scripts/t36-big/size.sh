#!/bin/bash
. $(dirname $0)/env.sh; cd $T
for d in A B C; do [ -f $d.pid ] && echo "$d rss $(awk '/VmRSS/{r=$2}/VmHWM/{h=$2}END{printf "%d MB, peak %d MB",r/1024,h/1024}' /proc/$(cat $d.pid)/status 2>/dev/null) $(stat -Lc '%n %s' T/worlds/${1:-big}/$d/projects/lab.sqlite* 2>/dev/null | awk '{n=$1;sub(/.*lab/,"",n);printf "%s %.1f MB; ",n,$2/1e6}')"; done; cut -d' ' -f1-2 /proc/loadavg
