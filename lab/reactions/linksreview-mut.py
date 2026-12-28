import sys,re
W='/home/user/wt/linksreview-mut/backend/FwLite/'
def sub(f,a,b):
    p=W+f; s=open(p).read()
    if s.count(a)!=1: print('COUNT',s.count(a)); sys.exit(3)
    open(p,'w').write(s.replace(a,b))
RC='LcmCrdt/Changes/Dynamic/RefreshComplexFormComponentChange.cs'; A='LcmCrdt/Changes/Entries/AddEntryComponentChange.cs'
E='MiniLcm/SyncHelpers/EntrySync.cs'; H='LcmCrdt/HistoryService.cs'; F='FwDataMiniLcmBridge/Api/FwDataMiniLcmApi.cs'; R='LcmCrdt/Data/MiniLcmRepository.cs'; C='LcmCrdt/Changes/Dynamic/CopiedDataReactions.cs'
M={
'1 reaction: second move overwrites FollowedSenseFrom':lambda:sub(RC,'entity.FollowedSenseFrom ??= entity','entity.FollowedSenseFrom = entity'),
'2 add: replaced link is not deleted':lambda:sub(A,'foreach (var replaced in sameLinks) context.Emit(new DeleteChange<ComplexFormComponent>(replaced.Id));',''),
'3 add: old link lives though its named entry is deleted':lambda:sub(A,'(useOldRules && await context.IsObjectDeleted(ComponentEntryId))','false'),
'4 sync: links not matched to the senses entry':lambda:sub(E,'if (!entry.Components.Concat(entry.ComplexForms).Any(HasMoved)) return entry;','return entry;'),
'5 sync: adds before removes':lambda:sub(E,'var (changes, remainingEntries) = await RemoveComplexFormsAndComponents(beforeEntries, afterEntries, api);','var (changes, remainingEntries) = (0, beforeEntries);'),
'6 history: shows what only another change did':lambda:sub(H,'from change in changeEntities.InnerJoin(c =>\n                c.CommitId == commit.Id && c.EntityId == entityId)','from change in changeEntities.LeftJoin(c =>\n                c.CommitId == commit.Id && c.EntityId == entityId)\n            where snapshot.Id != null || change.EntityId != null'),
'7 reaction: component follows but FollowedSenseFrom not stored':lambda:sub(RC,'entity.FollowedSenseFrom ??= entity.ComponentEntryId;',''),
'8 sync: links listed on both entries are both synced':lambda:sub(E,'Variants = [.. entry.Variants.Where(v => !entryIds.Contains(v.VariantEntryId))],\n                    ComplexForms = [.. entry.ComplexForms.Where(c => !entryIds.Contains(c.ComplexFormEntryId))],',''),
'9 fw: deleting one target deletes the whole ref':lambda:sub(F,'RemoveAll(entryRef.ComponentLexemesRS, target);\n                    DeleteIfEmpty(entryRef);','entryRef.Delete();'),
'10 repo: component found only under the callers entry':lambda:sub(R,'? await AsyncExtensions.SingleOrDefaultAsync(components, c => c.ComponentSenseId == senseId)','? await AsyncExtensions.SingleOrDefaultAsync(components, c => c.ComponentSenseId == senseId && c.ComponentEntryId == complexFormComponent.ComponentEntryId)'),
'11 reaction: deleted links are listed as moved too (guard off)':lambda:sub(C,'if (before is null || before.EntryId == after.EntryId || after.DeletedAt is not null) return;','if (before is null || before.EntryId == after.EntryId) return;'),
}
k=[x for x in M if x.startswith(sys.argv[1]+' ')][0]; M[k](); print(k)
