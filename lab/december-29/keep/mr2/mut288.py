import subprocess,re
R='/home/user/wt/mergereader/backend/FwLite/'
T=R+'FwLiteProjectSync/MergedTexts.cs'; E=R+'FwLiteProjectSync/MergedEntries.cs'; L=R+'FwDataMiniLcmBridge/Api/LexEntryMerge.cs'
M=[('same text left',T,'isIn && !others.Contains(added)','isIn'),
('empty before',T,'added != "" && before != "" && added != before','added != "" && added != before'),
('domains',E,'HasTextsOf(into, sense) && sense.SemanticDomains.All(d => into.SemanticDomains.Any(o => o.Id == d.Id))','HasTextsOf(into, sense)'),
('all texts',E,'HasTextsOf(into, sense) && sense.Sem','sense.Sem'),
('rule off (236760bfd undone)',E,'foreach (var sense in gone.Where(s => !PartsOf(s).Any()))','foreach (var sense in gone.Where(s => false))'),
('only own entry',E,'foreach (var entry in before.Where(e => entries.ContainsKey(e.Id))) FindByTexts','foreach (var entry in before.Where(e => false)) FindByTexts'),
('definition ignored',E,'|| MergedTexts.IsAnyJoined(into.Definition, intoBefore.Definition, sense.Definition, [.. gone.Select(s => s.Definition)])',''),
('recordings joined (80351eda5 undone)',L,'        foreach (var field in metaData.GetFields(from.ClassID, true, (int)CellarPropertyTypeFilter.All).Where(f => !metaData.get_IsVirtual(f)))','        foreach (var field in Array.Empty<int>())'),
('chosen sense recording',L,'        if (result is not null) TakeChosenRecordings(sense.Definition, into.Definition, result.Definition);\n',''),
('chosen form recording',L,'        if (source.LexemeFormOA is { } sourceForm && target.LexemeFormOA is { } targetForm) TakeChosenRecordings(sourceForm.Form, targetForm.Form, result.LexemeForm);\n',''),
]
for n,f,a,b in M:
    o=open(f).read(); assert a in o,n
    open(f,'w').write(o.replace(a,b,1))
    try:
        p=subprocess.run(['/tmp/run/dn','test',R+'FwLiteProjectSync.Tests','--filter','FullyQualifiedName~MergedEntriesTests|FullyQualifiedName~MergeRecordingTests|FullyQualifiedName~WhatLiteAddedToAMeaning'],capture_output=True,text=True)
        l=[x.strip()[:150].replace('Failed FwLiteProjectSync.Tests.','') for x in p.stdout.split('\n') if re.search(r'^  Failed |error CS|Passed!|Failed!',x)]
        print(n,'=>',len(l)-1,'|',' | '.join(sorted(set(l))[:3]),flush=True)
    finally: open(f,'w').write(o)
