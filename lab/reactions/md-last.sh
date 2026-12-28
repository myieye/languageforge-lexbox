cd /home/user/wt/mergedyn/backend/FwLite
/tmp/run/dn test LcmCrdt.Tests --filter "FullyQualifiedName~MergeChangesTests|FullyQualifiedName~MiniLcmTests.MergeEntries|FullyQualifiedName~DataModelSnapshot|FullyQualifiedName~ChangeSerialization|FullyQualifiedName~ModelVersionUpgrade" > /tmp/run/md-15.log 2>&1
/tmp/run/dn test FwLiteProjectSync.Tests --filter "FullyQualifiedName~Merge" > /tmp/run/md-16.log 2>&1
echo finished
