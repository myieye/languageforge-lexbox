import re,subprocess,os
C='backend/FwHeadless/Services/SendReceiveHelpers.cs'; T='backend/Testing/FwHeadless/Services/InterruptedSendReceiveTests.cs'
full,tf=open(C).read(),open(T).read()
def rep(t,a,b): assert t.count(a)==1,(t.count(a),a); return t.replace(a,b)
def cutm(t,name):
    i=t.index(' '+name+'('); s=max(t.rfind('\n    }\n',0,i)+len('\n    }\n\n'),0); e=t.index('\n    }\n',i)+len('\n    }\n\n'); return t[:s]+t[e:]
v4=full; t4=tf
v3=rep(v4,'''        // As at the start of a Send/Receive. But Chorus takes it for a failure if there was something to recover.
        await Task.Run(() => new HgRepository(folder, progress).RemoveOldLocks());
        await ExecuteHgSuccess("hg recover", folder, progress, allowedExitCodes: [0, 1], timeoutSeconds: 600);
''','''        await Task.Run(() =>
        {
            // As at the start of a Send/Receive
            var repository = new HgRepository(folder, progress);
            repository.RemoveOldLocks();
            repository.RecoverFromInterruptedTransactionIfNeeded();
        });
''')
v3=rep(v3,'''The next Send/Receive does it again. After an interrupted clone there may be no revision yet.
        var revision = (await CheckedOutRevisions(folder, progress)).FirstOrDefault() ?? "tip";
        await ExecuteHgSuccess($"hg update --clean {revision}"''','''The next Send/Receive does it again.
        await ExecuteHgSuccess("hg update --clean ."''')
t3=cutm(cutm(t4,'TheProjectCanBeSynced_WhenItsFirstCloneIsStopped'),'OurChangesAreKept_WhenHgIsStoppedDuringATransaction')
a=v3.index("        if (result.ExitCode == 0) return !string"); b=v3.index('\n    }',a)
v2=v3[:a]+'        return result.ExitCode != 0 || !string.IsNullOrWhiteSpace(result.StandardOutput);'+v3[b:]
t2=cutm(t3,'OurChangesAreKept_WhenHgCannotSayWhatHasChanged')
v1=rep(v2,'''        {
            // It updates only to what it has pulled itself. All our changes are committed now.
            if (await PulledButNotUpdatedTo(project.ProjectFolder, progress ?? new NullProgress()) > 0)
                await RebuildFwData(project.ProjectFolder, fdoDataModelVersion, progress ?? new NullProgress());
            File.Delete(unfinished);
        }
''','@@').replace('is true)\n@@','is true) File.Delete(unfinished);\n')
v1=rep(v1,'''        await ThrowIfProjectHasNewerModel(folder, fdoDataModelVersion, progress);
''','')
v1=rep(v1,'''            await File.WriteAllTextAsync(unfinished, "");
            await RebuildFwData''','''            await ThrowIfProjectHasNewerModel(folder, fdoDataModelVersion, progress);
            await File.WriteAllTextAsync(unfinished, "");
            await RebuildFwData''')
head=subprocess.run(['git','show','HEAD:'+C],capture_output=True,text=True).stdout
i=v1.index('        // hg incoming exits with 1 if'); j=v1.index('    public static async Task CommitFile')
i2=head.index('        if (hgResult.ExitCode == 1)\n'); j2=head.index('    public static async Task CommitFile')
v1=v1[:i]+head[i2:j2]+v1[j:]
t1=cutm(t2,'WhatFieldWorksSentArrives_WhenStoppedBetweenThePullAndTheUpdate')
k=t1.index('        public Task<int> CountIncoming()'); t1=t1[:k]+t1[t1.index('        // Success would be false'):]
msgs=['Rebuild the project file if a Send/Receive was stopped while it wrote it\n\nLfMergeBridge copies over the file that is there. If only a picture had come in,\nthe recovery saw no reason to rebuild the file, and it stayed cut short.',
'Bring in what a stopped Send/Receive had pulled\n\nhg no longer counts it as incoming, and LfMergeBridge only updates to what it has\npulled itself, so it stayed out of sight until somebody sent something else.',
'Keep our changes when hg fails to say what a Send/Receive has changed\n\nA timeout counted as a change, and the project file with our changes was rebuilt.',
'Recover from a stopped first clone and a stopped hg transaction\n\nThe recovery failed every time if hg had not checked out any files yet, and once\nif there was a transaction to roll back.']
tr='\n\nCo-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>\nClaude-Session: https://claude.ai/code/session_01AM78WEZpVVecEvNgcevnAa'
for v,t,m in zip((v1,v2,v3,v4),(t1,t2,t3,t4),msgs):
    open(C,'w').write(v); open(T,'w').write(t)
    subprocess.run(['git','commit','-qam',m+tr],check=True)
