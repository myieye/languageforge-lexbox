import re,subprocess,sys
fs=subprocess.run(['git','diff','--name-only','--diff-filter=U'],capture_output=True,text=True).stdout.split()
known={'FwDataMiniLcmApi.cs':'t','LcmHelpers.cs':'b','Sorting.cs':'t','EntrySearchService.cs':'t'}
for f in fs:
    k=known.get(f.split('/')[-1])
    if not k: print('MANUAL',f); continue
    s=open(f).read()
    s=re.sub(r'<<<<<<< [^\n]*\n(.*?)=======\n(.*?)>>>>>>> [^\n]*\n',lambda m:(m[1]+m[2]) if k=='b' else m[2],s,flags=re.S)
    if f.endswith('FwDataMiniLcmApi.cs') and 'Func<ILexEntry, IList<ILexSense>, bool>? ExtraFieldsSearchPredicate' in s: s=s.replace('definitionMatch?.Invoke(entry) == true','definitionMatch?.Invoke(entry, entry.AllSenses) == true')
    open(f,'w').write(s); subprocess.run(['git','add',f])
