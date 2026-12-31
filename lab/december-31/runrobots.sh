#!/bin/bash
cd /home/user/wt/robot/lab/robot-user; export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna CHROMIUM=/opt/pw-browsers/chromium
EXTRA=--crowd ./many.sh /tmp/robot-user 5961 /tmp/robot-user/list.txt &
EXTRA=--crowd ./many.sh /tmp/robot-user 5971 /tmp/robot-user/list.txt &
wait; node summary.mjs /tmp/robot-user 96000-96999
