import subprocess,os,re
R='/home/user/wt-267/backend'; env=dict(os.environ,PATH='/root/.dotnet:'+os.environ['PATH'],DOTNET_ROOT='/root/.dotnet',TZ='Europe/Vienna')
M=[('media synced anyway','FwHeadless/Services/SyncHostedService.cs','if (skippedChange is null)\n            await mediaFileService','if (skippedChange is null || onlyHarmony)\n            await mediaFileService'),
('no check before Save','FwLite/FwLiteProjectSync/CrdtFwdataProjectSyncService.cs','            await ServerNeedsUpdateException.ThrowIfNeeded(crdt);\n            fwdata.Save();','            fwdata.Save();'),
('snapshot route unchecked','FwHeadless/Routes/MergeRoutes.cs','FindSkippedChange() is { } skippedChange)','FindSkippedChange() is { } skippedChange && commitId == default)')]
for n,f,a,b in M:
    p=f'{R}/{f}'; o=open(p,newline='').read(); assert o.count(a)==1,n
    open(p,'w',newline='').write(o.replace(a,b))
    try:
        t=subprocess.run(['dotnet','test','Testing/Testing.csproj','--filter','FullyQualifiedName~FwHeadless.Services.UnreadableChangeTests'],cwd=R,env=env,capture_output=True,text=True,timeout=280).stdout
        print('##',n,re.findall(r'(?:Passed|Failed)!.*Total: +\d+',t),sorted(set(re.findall(r'^ +Failed Testing.FwHeadless.Services.UnreadableChangeTests.(\S+)',t,re.M))),flush=True)
    finally: open(p,'w',newline='').write(o)
