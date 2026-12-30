until grep -q DONE /tmp/run/cft-plant.log; do sleep 1; done
cd /home/user/wt/cftargets/backend/FwLite
b(){ /tmp/run/dn build $1 --nologo -v q 2>&1 | grep -E " error " | sort -u; }
t(){ /tmp/run/dn test $1 --no-build --nologo --filter "$2" 2>&1 | grep -E "\[FAIL\]|Failed!|Passed!" | sed 's/\[xUnit.net [0-9:.]*\] *//' | cut -c1-220; }
D=MiniLcm/Models/CustomFieldDefinition.cs
echo "##### C: a name that isn't normalized gets another id"
sed -i 's/{name.Normalize(NormalizationForm.FormC)}/{name}{(name.IsNormalized() ? "" : "*")}/' $D; git diff --stat | tail -1
b LcmCrdt.Tests; b MiniLcm.Tests; b FwDataMiniLcmBridge.Tests
t MiniLcm.Tests "FullyQualifiedName~CustomFieldModelTests"
t LcmCrdt.Tests "FullyQualifiedName~ANameSpelled"
t FwDataMiniLcmBridge.Tests "FullyQualifiedName~ANameHasOneId"
git checkout -q -- $D
python3 - <<'P'
p=D='MiniLcm/Models/CustomFieldDefinition.cs'
s=open(p,encoding='utf-8-sig').read(); raw=open(p,'rb').read()[:3]
a="    /// and type has the same id, one of another type or class doesn't.\n"
assert s.count(a)==1
s=s.replace(a,a+"    /// The name is normalized to NFC. UUIDNext does that too, but the ids may not depend on what a library happens to do\n")
open(p,'w',encoding='utf-8-sig' if raw==b'\xef\xbb\xbf' else 'utf-8',newline='').write(s)
P
b LcmCrdt.Tests; b FwLiteProjectSync.Tests; b MiniLcm.Tests; b FwDataMiniLcmBridge.Tests
echo "##### clean"
t MiniLcm.Tests "FullyQualifiedName~CustomField" 
(t FwLiteProjectSync.Tests "FullyQualifiedName~CustomField|FullyQualifiedName~LiveSena3|FullyQualifiedName~ResumableTests" ) > /tmp/run/cft-final-sync.log &
t LcmCrdt.Tests "FullyQualifiedName~CustomField|FullyQualifiedName~UseChangesTests|FullyQualifiedName~DataModelSnapshotTests|FullyQualifiedName~SerializationTests|FullyQualifiedName~MigrationTests|FullyQualifiedName~ConfigRegistration|FullyQualifiedName~ActivitySubject"
wait; cat /tmp/run/cft-final-sync.log; git status --short; echo DONE2
