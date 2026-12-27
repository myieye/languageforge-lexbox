. /tmp/x/mut2/env.sh; cd $M; X='FullyQualifiedName~'; export SLOTS=2
while pgrep -f "run.py.*VariantTypeSync" >/dev/null || pgrep -f "run.py.*s-VariantSync" >/dev/null; do sleep 2; done
pkill -f runW.sh; pkill -f run.py; sleep 1; ps -eo pid,args | grep "/tmp/x/mut2/ps" | grep -v grep | awk '{print $1}' | xargs -r kill
for i in 1 2; do cp /home/user/wt-mt2/backend/FwLite/FwLiteProjectSync.Tests/bin/Debug/net11.0/MiniLcm.dll ps$i/; done
nice python3 run2.py dll/hand/FwLiteProjectSync.dll hand/U2.ids res2-U2.json 2 200 > runU2.log 2>&1
nice python3 run.py dll/FwLiteProjectSync.dll hand/s-CustomFieldsSync.ids resW-CustomFieldsSync.json "$X.CustomFieldSyncTests" 300 >> runW.log 2>&1
