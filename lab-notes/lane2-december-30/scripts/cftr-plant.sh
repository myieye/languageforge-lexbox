cd /home/user/wt/cftargets/backend/FwLite
P="LcmCrdt.Tests FwLiteProjectSync.Tests FwDataMiniLcmBridge.Tests"
b(){ /tmp/run/dn build $1 --nologo -v q 2>&1 | grep -E " error " | sort -u | cut -c1-250; }
t(){ /tmp/run/dn test $1 --no-build --nologo --filter "$2" 2>&1 | grep -E "\[FAIL\]|Failed!|Passed!" | sed 's/\[xUnit.net [0-9:.]*\] *//' | cut -c1-200; }
run(){ echo "##### $1"; git diff --stat | tail -1; for p in $P; do b $p; done
 (t FwLiteProjectSync.Tests "FullyQualifiedName~CustomFieldSyncTests" > /tmp/run/cftr-s.log) &
 t LcmCrdt.Tests "FullyQualifiedName~CustomField"
 t FwDataMiniLcmBridge.Tests "FullyQualifiedName~FwDataMiniLcmBridge.Tests.CustomFieldTests"
 wait; cat /tmp/run/cftr-s.log; git checkout -q -- MiniLcm LcmCrdt FwDataMiniLcmBridge; }
C=LcmCrdt/Changes/CustomFieldChanges.cs; S=MiniLcm/SyncHelpers/CustomFieldDefinitionSync.cs; F=FwDataMiniLcmBridge/Api/FwDataMiniLcmApi.CustomFields.cs
sed -i '/entity.ListId = ListId;/d' $C
sed -i 's/if (before == after with { Name = before.Name }) return 0;/if (before == after || before.Name != after.Name) return 0;/' $S
sed -i 's/ListId = metadata.GetFieldListRoot(flid) is var.*/ListId = metadata.GetFieldListRoot(flid),/' $F
run "A: edit loses ListId | another spelling hides every other change | empty guid stored as a list"
sed -i '0,/public string? DestinationClass { get; }/s//[System.Text.Json.Serialization.JsonPropertyName("DestClass")] public string? DestinationClass { get; }/' $C
sed -i 's/after with { Name = before.Name }/after/' $S
run "B: other JSON name in create | accent fix undone"
sed -i 's/entity.DestinationClass = DestinationClass;/entity.DestinationClass = DestinationClass ?? entity.DestinationClass;/;s/entity.ListId = ListId;/entity.ListId = ListId ?? entity.ListId;/' $C
sed -i 's/{ Name = before.Name }/{ Name = before.Name, DestinationClass = before.DestinationClass }/' $S
run "C: null means keep the old one | sync ignores another class"
for p in $P; do b $p; done; git status --short; echo DONE
