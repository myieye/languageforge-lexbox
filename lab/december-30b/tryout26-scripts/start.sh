#!/bin/bash
# start.sh <A|B> <port>
cd /tmp/claude-0/-home-user/cd34954e-63ab-58cf-8362-b1ec21d20617/scratchpad/t26; setsid ./app.sh /home/user/wt/tryout26 $2 5921 /tmp/claude-0/-home-user/cd34954e-63ab-58cf-8362-b1ec21d20617/scratchpad/t26/$1 >/dev/null 2>&1 & echo $! > /tmp/claude-0/-home-user/cd34954e-63ab-58cf-8362-b1ec21d20617/scratchpad/t26/$1.pid; echo $! >> /tmp/claude-0/-home-user/cd34954e-63ab-58cf-8362-b1ec21d20617/scratchpad/t26/pids
