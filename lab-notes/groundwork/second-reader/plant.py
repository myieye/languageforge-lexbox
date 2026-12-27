import subprocess,os,re,sys
R='/home/user/wt-h16'
env=dict(os.environ,PATH='/root/.dotnet:'+os.environ['PATH'],DOTNET_ROOT='/root/.dotnet',TZ='Europe/Vienna')
S='src/SIL.Harmony/'
M=[
('RegenerateAll keeps last skipped',S+'SnapshotReplay.cs','firstSkipped ??= replay.FirstSkipped;','firstSkipped = replay.FirstSkipped ?? firstSkipped;'),
('RegenerateAll forgets to remember',S+'SnapshotReplay.cs','        await repo.RememberSkipped(firstSkipped);\n',''),
('UpdateSnapshots forgets to remember',S+'SnapshotReplay.cs','        await repo.RememberSkipped(replay.FirstSkipped);\n',''),
('Remember keeps newest',S+'Db/CrdtRepository.cs','oldest <= commit','oldest >= commit'),
('Reconcile uses skipped only if nothing listed',S+'ModelVersionService.cs','(oldestInvalidated is null || oldestSkipped < oldestInvalidated)','oldestInvalidated is null'),
('Send check removed',S+'DataModel.cs','UnreadableChangeException.ThrowIfNotFromNewerVersion(changeEntity, _crdtConfig.Value.CurrentModelVersion);',';'),
('Other version check removed',S+'DataModel.cs','if ((stored?.Version ?? 0) != _crdtConfig.Value.CurrentModelVersion)','if (false)'),
('Other version check only older',S+'DataModel.cs','if ((stored?.Version ?? 0) != _crdtConfig.Value.CurrentModelVersion)','if ((stored?.Version ?? 0) < _crdtConfig.Value.CurrentModelVersion)'),
('Find newest that may be skipped',S+'Db/CrdtRepository.cs','''            ORDER BY c.DateTime, c.Counter, c.Id
            LIMIT 1
            """).ToListAsync();
        if (commitIds is not [var commitId]) return null;
        return await Commits.SingleAsync(c => c.Id == commitId);
    }

    private const''','''            ORDER BY c.DateTime DESC, c.Counter DESC, c.Id DESC
            LIMIT 1
            """).ToListAsync();
        if (commitIds is not [var commitId]) return null;
        return await Commits.SingleAsync(c => c.Id == commitId);
    }

    private const'''),
('Unread applied failure not reported',S+'SnapshotWorker.cs','_firstSkipped ??= Skipped(commitChange, commit, exception);','if (failedTo == "read") _firstSkipped ??= Skipped(commitChange, commit, exception);'),
('No reprojection',S+'SnapshotReplay.cs','var restored = await RestoredSnapshots(baseline, rewoundIds, replay);','List<ObjectSnapshot> restored = []; _ = (object)RestoredSnapshots;'),
]
if len(sys.argv)>1: M=[M[int(i)] for i in sys.argv[1:]]
for n,f,a,b in M:
    p=f'{R}/{f}'; o=open(p).read()
    assert o.count(a)==1,(n,o.count(a))
    open(p,'w').write(o.replace(a,b))
    try:
        r=subprocess.run(['dotnet','test','src/SIL.Harmony.Tests','-p:TreatWarningsAsErrors=false','--','--filter-class','*UnreadableChangeTests',*([] if len(sys.argv)>1 else ['*ModelVersionTests','*ChangeConverterTests'])],cwd=R,env=env,capture_output=True,text=True,timeout=300)
        t=r.stdout
        print('##',n,'|',(re.search(r'failed: \d+',t) or re.search(r'error.*',t) or ['?'])[0],sorted(set(re.findall(r'^failed (\S+)',t,re.M)))[:5],flush=True)
    finally: open(p,'w').write(o)
