import sys
P='/home/user/wt/subsenses/backend/FwLite/'
def sub(f,a,b):
    s=open(P+f).read(); assert s.count(a)==1,(f,s.count(a)); open(P+f,'w').write(s.replace(a,b))
SVC='FwLiteProjectSync/CrdtFwdataProjectSyncService.cs'
if sys.argv[1]=='B':
    # never clears a parent; dry run writes to the real project
    sub('LcmCrdt/MiniLcmImp/CrdtSenseApi.cs','.Where(s => s.Stored != s.Actual)','.Where(s => s.Actual != null && s.Stored != s.Actual)')
    sub(SVC,'await crdt.CopySenseParents(fwdata.GetSenseParents())','await ((CrdtMiniLcmApi)realCrdt).CopySenseParents(fwdata.GetSenseParents())')
    sub(SVC,'        using var activity = FwLiteProjectSyncActivitySource.Value.StartActivity();\n        if (crdtApi','        using var activity = FwLiteProjectSyncActivitySource.Value.StartActivity();\n        var realCrdt = crdtApi;\n        if (crdtApi')
if sys.argv[1]=='C':
    sub(SVC,"        using var activity = FwLiteProjectSyncActivitySource.Value.StartActivity();\n        if (crdtApi","        using var activity = FwLiteProjectSyncActivitySource.Value.StartActivity();\n        var realCrdt = crdtApi;\n        if (crdtApi")
    # copies before the edits reached FieldWorks
    sub(SVC,'        var syncResult = projectSnapshot is null','        var early = fwdata.GetSenseParents();\n        var syncResult = projectSnapshot is null')
    sub(SVC,"await crdt.CopySenseParents(fwdata.GetSenseParents())","await ((CrdtMiniLcmApi)realCrdt).CopySenseParents(early)")
