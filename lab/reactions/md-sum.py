import re,sys
t=open(sys.argv[1]).read()
for m in re.finditer(r'\n  Failed (\S.*?) \[.*?\n  Error Message:\n(.*?)\n  Stack Trace',t,re.S):
    msg=m.group(2); print('*',m.group(1).replace('LcmCrdt.Tests.Merging.MergeChangesTests.','')[:170])
    print('   ',re.sub(r'\s+',' ',msg)[:int(sys.argv[2]) if len(sys.argv)>2 else 420])
print(re.findall(r'(?:Passed|Failed)! .*',t))
