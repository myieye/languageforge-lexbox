cd /tmp/claude-0/-home-user/57d8fce8-206e-555a-9d32-b1e97576f2f5/scratchpad/mut
COPIES=lc TESTDLL=LcmCrdt.Tests.dll SLOTS=2 nice python3 run.py dll/MiniLcm.dll idsF.txt resF.json 'FullyQualifiedName~MiniLcmTests.ExampleSentence|FullyQualifiedName~MiniLcmTests.UpdateEntry|FullyQualifiedName~MiniLcmTests.ComplexForm|FullyQualifiedName~MiniLcmTests.VariantTests' 400 >> runF.log 2>&1
SLOTS=2 nice python3 run.py dll/MiniLcm.dll idsW.txt resW.json 'FullyQualifiedName~AddedWritingSystemSyncTests' 400 >> runF.log 2>&1
SLOTS=2 nice python3 run.py dll/MiniLcm.dll idsG.txt resG.json 'FullyQualifiedName~SyncChangeCount|FullyQualifiedName~CustomFieldSyncTests' 400 >> runF.log 2>&1
