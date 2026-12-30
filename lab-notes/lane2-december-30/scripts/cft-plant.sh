cd /home/user/wt/cftargets/backend/FwLite
b(){ /tmp/run/dn build $1 --nologo -v q 2>&1 | grep -E " error " | sort -u; }
t(){ /tmp/run/dn test $1 --no-build --nologo --filter "$2" 2>&1 | grep -E "\[FAIL\]|Failed!|Passed!" | sed 's/\[xUnit.net [0-9:.]*\] *//' | cut -c1-220; }
run(){ echo "##### $1"; b LcmCrdt.Tests; b FwLiteProjectSync.Tests; b FwDataMiniLcmBridge.Tests; b MiniLcm.Tests
 t MiniLcm.Tests "FullyQualifiedName~CustomFieldModelTests"
 t LcmCrdt.Tests "FullyQualifiedName~ANewDefinition_Keeps|FullyQualifiedName~ANameSpelled|FullyQualifiedName~AFieldRemadeWithAnotherList"
 t FwDataMiniLcmBridge.Tests "FullyQualifiedName~ANameHasOneId|FullyQualifiedName~ATypeIsSpelled|FullyQualifiedName~Definitions_AreRead|FullyQualifiedName~AListField"
 t FwLiteProjectSync.Tests "FullyQualifiedName~AListFieldRemade|FullyQualifiedName~IsNotUpdatedForever"
 git checkout -q -- MiniLcm LcmCrdt FwDataMiniLcmBridge; }
D=MiniLcm/Models/CustomFieldDefinition.cs
sed -i 's/{name.Normalize(NormalizationForm.FormC)}/{name}/' $D
sed -i '0,/            WsSelector = WsSelector,/s///' LcmCrdt/Changes/CustomFieldChanges.cs
git diff --stat; run "A: name not normalized; create loses the writing system choice"
sed -i 's/NormalizationForm.FormC/NormalizationForm.FormKC/' $D
sed -i 's/=> "RA"/=> "ReferenceAtomic"/;s/metadata.GetDstClsId(flid) == 0 ? null : //' FwDataMiniLcmBridge/Api/FwDataMiniLcmApi.CustomFields.cs
sed -i 's/{ Name = before.Name }/{ Name = before.Name, ListId = before.ListId, DestinationClass = before.DestinationClass }/' MiniLcm/SyncHelpers/CustomFieldDefinitionSync.cs
git diff --stat; run "B: NFKC; RA spelled out; class 0 named; sync ignores list"
b LcmCrdt.Tests; b FwLiteProjectSync.Tests; b FwDataMiniLcmBridge.Tests; b MiniLcm.Tests; git status --short; echo DONE
