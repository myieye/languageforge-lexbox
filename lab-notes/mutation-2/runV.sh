. /tmp/x/mut2/env.sh; cd $M
for l in MergeSync MergedEntries U; do nice python3 run2.py dll/hand/FwLiteProjectSync.dll hand/$l.ids res2-$l.json 2 90 >> runV.log 2>&1; done
