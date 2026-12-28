import sys,subprocess
W='/home/user/wt/mergeformat-mut/backend/FwLite/'
MC='LcmCrdt/Changes/Merging/MergeChange.cs';UM='LcmCrdt/Changes/Merging/UndoMergeChange.cs';MR='LcmCrdt/Changes/Dynamic/MergeReactions.cs';EM='LcmCrdt/Merging/EntryMerge.cs'
L='LcmCrdt.Tests';S='FwLiteProjectSync.Tests'
MCT='FullyQualifiedName~MergeChangesTests'
M={
 # review's fixes
 'R1-included-ignored':(MC,' || entity.HasOtherMergesThan(Included, EntityId)','',L,MCT+'.AChain'),
 'R1b-senses-get-no-included':(MC,'included: included, edits: edits','edits: edits',L,MCT+'.AChain|FullyQualifiedName~MergeEntriesTests'),
 'R1c-writer-leaves-out-senses':('LcmCrdt/MiniLcmImp/CrdtMergeApi.cs','await MergedInto([source.Id, target.Id, .. combinedSenses?.Keys ?? [], .. combinedSenses?.Values.Distinct() ?? []])','await MergedInto([source.Id, target.Id])',L,'FullyQualifiedName~MergeEntriesTests'),
 'R1d-writer-sync-no-included':('LcmCrdt/MiniLcmImp/CrdtMergeApi.cs','included: await MergedInto([senseId, intoId])','included: null',S,'FullyQualifiedName~MergeSyncTests'),
 'R2-undo-any-merge':(UM,'        if (IntoId is { } intoId && merged.IntoId != intoId) return;\n','',L,MCT+'.Undo'),
 'R3-repeat-not-marked-component':('LcmCrdt/Changes/Entries/AddEntryComponentChange.cs','component.DroppedByMerge = isRepeated;','',L,MCT+'.Undo'),
 'R3b-repeat-not-marked-variant':('LcmCrdt/Changes/Entries/AddVariantChange.cs','variant.DroppedByMerge = isRepeated;','',L,MCT+'.Undo'),
 'R3c-deleted-link-comes-back':('LcmCrdt/Objects/MiniLcmCrdtAdapter.cs','            if (Obj is ComplexFormComponent component) component.DroppedByMerge = false;\n','',L,MCT+'.Undo'),
 'R4-allomorph-not-evidence':('FwLiteProjectSync/MergedEntries.cs','if (TheOnly(holders.Where(id => HasAllomorphOf(entry, id))) is { } holderId) entries[entry.Id] = holderId;','',S,'FullyQualifiedName~MergeSyncTests.MergedInFieldWorks|FullyQualifiedName~MergedEntriesTests'),
 'R4b-homograph-is-evidence':('FwLiteProjectSync/MergedEntries.cs','!MergedTexts.IsFormWith(entriesAfter[intoId].LexemeForm, entry.LexemeForm) && HasFormOf(entry, intoId)','HasFormOf(entry, intoId)',S,'FullyQualifiedName~MergeSyncTests|FullyQualifiedName~MergedEntriesTests'),
 'R4c-first-of-two-holders':('FwLiteProjectSync/MergedEntries.cs','if (TheOnly(holders.Where(id => HasAllomorphOf(entry, id))) is { } holderId)','if (holders.FirstOrDefault(id => HasAllomorphOf(entry, id)) is var holderId && holderId != default)',S,'FullyQualifiedName~MergeSyncTests|FullyQualifiedName~MergedEntriesTests'),
 'R5-snow-storm':('FwLiteProjectSync/MergedTexts.cs','return texts.Any(t => Text(t.Key) == t.Value)\n            && texts','return texts',S,'FullyQualifiedName~MergedEntriesTests|FullyQualifiedName~MergeSyncTests'),
 'R5b-only-whole':('FwLiteProjectSync/MergedTexts.cs',' && (text == t.Value || text.EndsWith(" " + t.Value, StringComparison.Ordinal))',' && text == t.Value',S,'FullyQualifiedName~MergedEntriesTests|FullyQualifiedName~MergeSyncTests'),
 'R6-other-spelling-merged':('FwDataMiniLcmBridge/Api/LexEntryMerge.cs','            if (same.Form.AvailableWritingSystemIds.Any(ws => same.Form.get_String(ws).Text is { Length: > 0 } other && other != headword.Form.get_String(ws).Text)) continue;\n','','FwDataMiniLcmBridge.Tests','FullyQualifiedName~MergeEntries'),
 # mine
 'N1-edits-always':(MC,'        if (entity.DeletedAt is not null)\n        {\n            if (entity.Merged?.IntoId == IntoId && !lacksTexts) ApplyEdits(context);\n            return;\n        }\n','        if (entity.DeletedAt is not null) { ApplyEdits(context); return; }\n',L,MCT+'.TheChosen|'+MCT+'.TheTexts'),
 'N2-same-merge-no-edits':(MC,'            if (entity.Merged?.IntoId == IntoId && !lacksTexts) ApplyEdits(context);\n','',L,MCT+'.TheTexts'),
 'N3-sense-edits-with-entry':(MC,'            if (CombinedSenses?.Any(c => c.IntoId == edit.EntityId) is not true) context.Emit(edit);','            context.Emit(edit);',L,MCT+'.TheChosen'),
 'N4-undo-edits-always':(UM,'        if (entity is not { DeletedAt: not null, Merged: { } merged }) return;','        if (entity is not { DeletedAt: not null, Merged: { } merged }) { foreach (var edit in Edits ?? []) context.Emit(edit); return; }',L,MCT+'.UndoTwice'),
 'N5-unknown-edit-dropped':('LcmCrdt/Changes/Merging/Merges.cs','edits?.OfType<OpaqueChange>().FirstOrDefault() is { } unknown ? throw new NotSupportedException($"{unknown.TypeName} is from a newer app")\n            : ','',L,'FullyQualifiedName~ChangeSerializationTests.AMerge'),
 'N10-target-unknown-allowed':(MC,'|| lacksTexts ||','||',L,MCT+'.TwoWords'),
 'N11-target-writer-leaves-out-target':('LcmCrdt/MiniLcmImp/CrdtMergeApi.cs','await MergedInto([source.Id, target.Id, .. combinedSenses?.Keys ?? [], .. combinedSenses?.Values.Distinct() ?? []])','await MergedInto([source.Id, .. combinedSenses?.Keys ?? []])',L,'FullyQualifiedName~MergeEntriesTests'),
 'N12-same-merge-hides-others':(MC,'== IntoId && !lacksTexts)','== IntoId)',L,MCT+'.TheTexts'),
 'N13-undo-hides-others':(UM,'is not IMergeable edited || !edited.HasOtherMergesThan(Included, EntityId)','is not null',L,MCT+'.Undo_Leaves'),
 'N14-undo-writer-no-included':(EM.replace('EntryMerge','EntryMergeUndo'),', [.. included.Where(id => id != merged.Id)])]',')]',L,MCT+'.Undo|FullyQualifiedName~MergeEntriesTests'),
 'N15-siblings-unknown':(MC,', .. CombinedSenses?.Select(c => c.SenseId) ?? []]',']',L,MCT+'.TheTexts'),
 'N6-delete-senses-forgotten':(MR,'        if (after is not Entry) return;','        return;',L,MCT+'.TheWordWith|'+MCT+'.TheRemaining|'+MCT+'.Somebody'),
 'N7-delete-knows-nothing':(MR,'(into.MergedHere ?? []).Except(known)','(into.MergedHere ?? [])',L,MCT+'.TheRemaining|'+MCT+'.Undo_After'),
 'N8-writer-leaves-out-senses':(EM,'            if (latest is Entry)','            if (latest is null)',L,MCT+'.TheWordWith'),
 'N9-cascade-counts-as-delete':(MR,'.FirstOrDefault(c => c.EntityId == after.Id) is not { } delete) return;','.FirstOrDefault() is not { } delete) return;',L,MCT+'.Undo_After|'+MCT+'.TheRem|'+MCT+'.TheWord'),
 'N17-deleted-merged-one-comes-back':('LcmCrdt/Objects/MiniLcmCrdtAdapter.cs','merged with { IsDeletedToo = true }','merged',L,MCT+'.BothAre'),
 'N16-edits-in-server-order':('LcmCrdt/Changes/Merging/EditsJsonConverter.cs','edit.Insert(0, CrdtConstants.ChangeDiscriminatorProperty, type);','edit.Add(CrdtConstants.ChangeDiscriminatorProperty, type);',L,'FullyQualifiedName~ChangeSerializationTests'),
}
if __name__=='__main__':
  out=open('/tmp/run/mf-mut.txt','a')
  for name in (sys.argv[1:] or M):
    f,old,new,proj,flt=M[name]; p=W+f; s=open(p).read()
    if s.count(old)!=1: out.write(f'== {name} NOT APPLIED {s.count(old)}\n'); out.flush(); continue
    open(p,'w').write(s.replace(old,new))
    r=subprocess.run(['/tmp/run/dn','test',W+proj,'--filter',flt,'-v','q','--nologo'],capture_output=True,text=True)
    lines=[l.strip()[:170] for l in r.stdout.splitlines() if l.strip().startswith('Failed ') or ': error' in l or 'Failed:' in l]
    out.write(f'== {name}\n'+'\n'.join(sorted(set(lines))[-1:]+sorted(set(lines))[:3])+'\n'); out.flush()
    open(p,'w').write(s)
  out.write('ALL DONE\n')
