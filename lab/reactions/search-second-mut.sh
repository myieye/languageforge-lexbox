export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna
W=/home/user/wt/saves-s; I=$W/backend/FwLite/LcmCrdt/FullTextSearch/UpdateEntrySearchTableInterceptor.cs; S=$W/backend/FwLite/LcmCrdt/FullTextSearch/EntrySearchService.cs; H=$W/backend/harmony/src/SIL.Harmony/SnapshotReplay.cs
run(){ cd $W; echo "=== $1"; git diff --stat -- $I $S $H | tail -1
 cd backend/FwLite; timeout 900 /tmp/run/dn test LcmCrdt.Tests/LcmCrdt.Tests.csproj --filter "FullyQualifiedName~SearchIndexStaysCurrentTests" </dev/null 2>&1 | grep -E '^  Failed |error |Failed!|Passed!' | cut -c1-200
 cd Throwaway; timeout 500 /tmp/run/dn build Throwaway.csproj -clp:ErrorsOnly </dev/null 2>&1 | grep -E 'error' | sort -u | head -3
 mkdir -p /tmp/claude-0/m; timeout 300 dotnet bin/Debug/net11.0/LcmCrdt.Tests.dll random /tmp/claude-0/m 101 108 </dev/null 2>&1 | grep -E 'BAD|random done|^WRONG' | cut -c1-160
 rm -rf /tmp/claude-0/m; cd $W; git checkout -q -- $I $S $H; }
python3 - $I <<'P' 
import sys;p=sys.argv[1];s=open(p).read();n=s.replace('LexemeForm LIKE {key} OR CitationForm LIKE {key}','instr(LexemeForm, {wsId.Code}) OR instr(CitationForm, {wsId.Code})');assert n!=s;open(p,'w').write(n)
P
run "a: writing system lookup is case sensitive"
python3 - $I <<'P'
import sys;p=sys.argv[1];s=open(p).read();n=s.replace('&& previous == RecordOf(change.Entity);','&& RecordOf(change.Entity) is { } now && (previous.Id, previous.Headword, previous.Gloss, previous.Definition) == (now.Id, now.Headword, now.Gloss, now.Definition);');assert n!=s;open(p,'w').write(n)
P
run "b: a lexeme form hidden behind a citation form counts as same"
python3 - $I <<'P'
import sys;p=sys.argv[1];s=open(p).read();n=s.replace('''            await EntrySearchService.RegenerateEntrySearchTable(dbContext);
            return;
        }

        Entry[]''','''            return;
        }

        Entry[]''');assert n!=s;open(p,'w').write(n)
P
run "c: above the threshold nothing is rebuilt"
python3 - $H <<'P'
import sys;p=sys.argv[1];s=open(p).read();n=s.replace('if (rewound.TryGetValue(entityId, out var snapshot)) preBatch[entityId] = snapshot;','_ = rewound;');assert n!=s;open(p,'w').write(n)
P
run "d: previous is the state at the checkpoint, not before the batch"
python3 - $S <<'P'
import sys;p=sys.argv[1];s=open(p).read();n=s.replace('Guid[] outdated = [.. removed, .. searchRecords.Select(r => r.Id)];','Guid[] outdated = [.. removed.Take(1), .. searchRecords.Select(r => r.Id)];');assert n!=s;open(p,'w').write(n)
P
run "e: only the first deleted word of a save is removed"
echo ALLDONE
