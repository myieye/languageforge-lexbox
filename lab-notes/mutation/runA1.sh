cd /tmp/claude-0/-home-user/57d8fce8-206e-555a-9d32-b1e97576f2f5/scratchpad/mut
SLOTS=${1:-1} python3 run.py dll/MiniLcm.dll idsA2.txt resA.json 'FullyQualifiedName~DiffTests||(FullyQualifiedName~CrdtEntrySyncTests|FullyQualifiedName~CrdtEntryMoveSyncTests|FullyQualifiedName~.WritingSystemSyncTests)&Category!=Slow' 400 >> runA.log 2>&1
