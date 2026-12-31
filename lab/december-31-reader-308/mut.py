import sys
r='/root/wt/r308pr/backend/FwLite/'
T='MiniLcm/SyncHelpers/SenseTree.cs'
M={
1:(T,"s => groups[s.Id]);","s => null);"),
2:(T,"!await isStillThere(parentId)","false"),
3:('MiniLcm/SyncHelpers/SyncContext.cs',"KnowsParentsBefore = treeIsArrangedLater && beforeEntries.Any(e => e.Senses.Exists(s => s.ParentSenseId is not null)),","KnowsParentsBefore = true,"),
4:('FwLiteProjectSync/CrdtFwdataProjectSyncService.cs',", treeIsArrangedLater: true",""),
5:(T,"parents.ContainsKey(oldParentId)))","true))"),
6:(T,"i => sizes[siblings[i].Id]","i => 1"),
7:(T,"if (!synced.TryGetValue(sense.Id, out var old)) return false;","if (!synced.TryGetValue(sense.Id, out var old)) return false;\n            if (knowsParentsBefore && old.ParentSenseId != sense.ParentSenseId && synced.TryGetValue(sense.ParentSenseId ?? default, out _)) return true;"),
}
f,a,b=M[int(sys.argv[1])]
s=open(r+f).read(); assert s.count(a)==1,(s.count(a),a); open(r+f,'w').write(s.replace(a,b))
