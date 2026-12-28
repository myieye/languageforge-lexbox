"""quick.py ids OUT : change types against the classes that are about them, in lc3"""
import json,re,subprocess,sys,os,time
B='/tmp/x/mut2'; m=json.load(open(B+'/hand/area3.map')); out=sys.argv[2]; res=json.load(open(out)) if os.path.exists(out) else {}
T=[(r'Comment|CommentThread','FieldsOfChanges ChangesFromTwoDevices CommentTests'),(r'CustomView|Plugin','FieldsOfChanges'),(r'CustomFieldChanges','FieldsOfChanges CustomFieldChangeTests CustomFieldTests'),
(r'Reversal','FieldsOfChanges ReversalEntryChangeTests'),(r'WritingSystem|SemanticDomain|PartOfSpeech|Publication','FieldsOfChanges ChangesFromTwoDevices WritingSystemChange SemanticDomainMixed ListItemCopies PublicationsTests PartOfSpeechTests'),
(r'Picture','ChangesFromTwoDevices PictureTests SenseChangeTests'),(r'Component','ChangesFromTwoDevices ComplexForm MovedSenseLinks'),(r'Variant','ChangesFromTwoDevices VariantChangeTests VariantToSense VariantTests'),
(r'MorphType','MorphType'),(r'Translation|ExampleSentence','ChangesFromTwoDevices LegacyTranslation TranslationChangeDes EmptyTranslationId ExampleSentenceTests'),(r'JsonPatch','JsonPatchChangeTests ReceivedPatch LegacyTranslation'),
(r'','ChangesFromTwoDevices SenseChangeTests CreateEntryTests SenseTests HomographNumber EntryRestore ComplexForm')]
for i in open(sys.argv[1]).read().split():
    if i in res: continue
    f,_,new=m[i]; cl=next(c for p,c in T if re.search(p,f)).split()
    if 'FollowMerges' in new: cl=['MergeChangesTests']+cl
    fl='('+'|'.join('FullyQualifiedName~'+c for c in cl)+')&FullyQualifiedName!~Random&FullyQualifiedName!~Undo&FullyQualifiedName!~Performance'
    open(B+'/'+sys.argv[3]+'/xunit.runner.json','w').write('{"stopOnFail": true}'); t=time.time()
    try: o=subprocess.run(['timeout','300','dotnet','test','LcmCrdt.Tests.dll','--nologo','--filter',fl],cwd=B+'/'+sys.argv[3]+'',env=dict(os.environ,MUT=i),capture_output=True,text=True); c=o.returncode; o=o.stdout
    except Exception as e: c,o=1,str(e)
    f2=(re.findall(r'^\s*Failed (\S.*?) \[',o,re.M) or re.findall(r'\]\s+(\S.*?) \[FAIL\]',o))[:2]
    r='survived' if c==0 and 'Passed!' in o else 'killed' if f2 else 'timeout' if c==124 else 'error'
    res[i]=dict(r=r,f=f2,s=round(time.time()-t)); json.dump(res,open(out,'w'),indent=0); print(i,r,res[i]['s'],[x.split('.Tests.')[-1][:90] for x in f2],flush=True)
