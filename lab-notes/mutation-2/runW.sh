. /tmp/x/mut2/env.sh; cd $M; X='FullyQualifiedName~'; export SLOTS=2
for i in 1 2; do cp /home/user/wt-mt2/backend/FwLite/FwLiteProjectSync.Tests/bin/Debug/net11.0/MiniLcm.dll ps$i/; done
nice python3 run2.py dll/hand/FwLiteProjectSync.dll hand/MergeSync.ids res2-MergeSync.json 2 90 >> runV.log 2>&1
nice python3 run2.py dll/hand/FwLiteProjectSync.dll hand/MergedEntries.ids res2-MergedEntries.json 2 90 >> runV.log 2>&1
mkdir -p clean; cp /home/user/wt-mt2/backend/FwLite/FwLiteProjectSync/bin/Debug/net11.0/FwLiteProjectSync.dll clean/
for i in 1 2; do cp clean/FwLiteProjectSync.dll ps$i/; done
r(){ nice python3 run.py dll/$1.dll hand/s-$2.ids resW-$2.json "$3" 300 >> runW.log 2>&1; }
r MiniLcm ReversalEntrySync "$X.ReversalEntrySyncTests"
r MiniLcm CustomFieldDefinitionSync "$X.CustomFieldSyncTests"
r MiniLcm CustomFieldValuesSync "$X.CustomFieldSyncTests"
r MiniLcm VariantSync "$X.VariantSyncTests&FullyQualifiedName!~Random"
r MiniLcm VariantTypeSync "$X.VariantSyncTests&FullyQualifiedName!~Random"
for i in 1 2; do cp /home/user/wt-mt2/backend/FwLite/FwLiteProjectSync.Tests/bin/Debug/net11.0/MiniLcm.dll ps$i/; done
r FwLiteProjectSync CustomFieldsSync "$X.CustomFieldSyncTests"
r FwLiteProjectSync CrdtFwdataProjectSyncService "$X.CustomFieldSyncTests|$X.ReversalEntrySyncTests||$X.WritingSystemCodeSyncTests|$X.SyncSaveTests|$X.MergeSyncTests.Killed|$X.InterruptedSnapshot|$X.ListItemSyncTests|$X.HiddenWritingSystem|$X.AudioWritingSystemSync||$X.SyncTests&FullyQualifiedName!~Sena3&Category!=Slow"
