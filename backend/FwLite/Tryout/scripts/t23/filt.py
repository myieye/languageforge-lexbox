import subprocess,sys,re
o=subprocess.run(['python3','/home/user/wt/tryout23/backend/FwLite/Tryout/scripts/fwdiff.py',*sys.argv[1:]],capture_output=True,text=True).stdout
o=re.sub(r'<objsur guid="(\w{8})[^>]*>',r'\1',o); o=re.sub(r'</?(\w+)( [^>]*)?>',lambda m:'' if not m.group(2) else '['+m.group(2).strip()+']',o)
print(re.sub(r"'(DoNotUseForParsing|HomographNumber|IsAbstract|MorphoSyntaxAnalysis|LayoutPos|Location\w+|MorphType|Custom:Count|@owner)': '[^']*',? ?",'',o)[:int(__import__('os').environ.get('N','5000'))])
