#!/bin/bash
# start.sh <A|B> <port>
cd /scratch/t27; setsid ./app.sh /home/user/wt/tryout27 $2 5821 /scratch/t27/$1 >/dev/null 2>&1 & echo $! > /scratch/t27/$1.pid; 
