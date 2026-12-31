# writes lab-notes/replays.md from the results; the findings of this job are proposals, not on the list
import sys,re,collections; sys.path.insert(0,'/tmp/run/r2')
import parse
src=open('/tmp/run/r2/replays-start.md').read()
order=[l.split('\t')[1] for l in open('/home/user/wt/replays2/backend/FwLite/SyncChecks/Replay/elawa-dev-flex.tsv')]
R={c:r for c,r in parse.res.items()}
for c,r in R.items():
    if 'Crash' in r[1]: print('CRASH',c,r[1])
never=[c for c in re.findall(r'\b[0-9a-f]{12}\b',src.split('## Never replayed')[1].split('## How to go on')[0]) if c not in R]
try: order2=[c for c in open('/tmp/run/r2/order2.txt').read().split() if c in never]
except: order2=never
assert set(order2)==set(never),(len(order2),len(never))
clean=[c for c in order if c in R and R[c][0]=='Passed' and not R[c][1]]; bad=[c for c in order if c in R and c not in clean]
FIXED=['bf4aab5cc8d2','478635e7715d']; assert all(c in clean for c in FIXED)
cnt=collections.defaultdict(dict)
for c in bad:
    for f in R[c][1].split('; '):
        m=re.match(r'(\w+): (.*) x(\d+)$',f); cnt[(m[1],m[2])][c]=int(m[3])
exec(open('/tmp/run/r2/groups.py').read())   # GROUPS: [(situation, proof, [(kind, subject, commits or None)])]
used=set(); rows=[]
for sit,proof,fs in GROUPS:
    lines=[]
    for k,s,cs in fs:
        have=cnt[(k,s)]; cs=[c for c in (cs or have) if c in have]
        for c in cs: assert (k,s,c) not in used,(k,s,c); used.add((k,s,c))
        if cs: lines.append(f"  - `{k}`, `{s}`: "+', '.join(f'{c} ({have[c]})' for c in cs))
    if lines: rows.append(f"- **{sit}** {proof}\n"+'\n'.join(lines))
rest=[(k,s,c) for (k,s),v in cnt.items() for c in v if (k,s,c) not in used]
print('ran',len(R),'clean',len(clean),'bad',len(bad),'left',len(never),'UNEXPLAINED',rest)
head,tail=src.split('## Never replayed')[0],src.split('## How to go on')[1]
head=re.sub(r'State of December 30, 2026, on `claude/lab-replays`\.','State of December 30, 2026, on `claude/lab-replays-2`.',head)
head=re.sub(r'\*\*152 replayed, 369 never\.\*\*.*',f"**{152+len(R)} replayed, {len(never)} never.** No replay crashed. The first 152 have no finding that isn't on the list in `Replay/ReplayKnownFailures.cs`. Of the {len(R)} after them, {len(bad)} have findings that are only proposed below, so these replays fail until somebody has judged them. Nobody but Claude has judged the entries under `OutsideTheNormalRun` either.",head)
new=f"""## The next {len(R)}

Chosen to differ most from the ones before: by what was edited in the same entry, not only by the kinds of change in the list of commits. They ran on 8e90d170f, and the last 32 with the fix below.

- No finding ({len(clean)}): {' '.join(clean)}
- Findings, proposed below ({len(bad)}): {' '.join(bad)}

### Fixed

In {' and '.join(FIXED)}, words without a headword still had homograph numbers, and FLEx set them to 0. Sync wrote the old numbers to FLEx again and liblcm took them out, so only the dates of these words changed. Fixed in #293 with a test that failed first. Both replays are clean now.

### Proposed for the list, not approved

Each was traced in the raw files of the two commits. The number is the count. None of them loses data that a user entered.

{chr(10).join(rows)}

"""
out=head.rstrip()+'\n\n'+new+f"## Never replayed\n\nThose that differ most from the replayed ones first, so start at the top.\n\n{' '.join(order2)}\n\n## How to go on"+tail
open('/home/user/wt/replays2/lab-notes/replays.md','w').write(out)
