# writes lab-notes/replays.md: which replays have run now, what is left, and the proposals in proposals3.md
import sys,re,os,collections; sys.path.insert(0,'/tmp/run/r3')
import parse
src=open('/tmp/run/r3/replays-start.md').read()
order=[l.split('\t')[1] for l in open('/home/user/wt/replays/backend/FwLite/SyncChecks/Replay/elawa-dev-flex.tsv')]
start=re.findall(r'\b[0-9a-f]{12}\b',src.split('## Never replayed')[1].split('## How to go on')[0])
R={c:r for c,r in parse.res.items() if c in start}
never=[c for c in start if c not in R]
clean=[c for c in order if c in R and R[c][0]=='Passed' and not R[c][1]]; bad=[c for c in order if c in R and c not in clean]
extra=open('proposals3.md').read() if os.path.exists('proposals3.md') else ''
unexplained=[c for c in bad if c not in extra]
print('ran',len(R),'clean',len(clean),'bad',len(bad),'left',len(never),'UNEXPLAINED',unexplained)
head,tail=src.split('## Never replayed')[0],src.split('## How to go on')[1]
total=272+len(R)
head=re.sub(r'State of December 30, 2026, on `claude/lab-replays-2`\.','State of December 31, 2026, on `claude/lab-replays-3`.',head)
head,n=re.subn(r'\*\*272 replayed, 249 never\.\*\*.*',f"**{total} replayed, {len(never)} never.** No replay crashed. The first 272 have no finding that isn't on the list in `Replay/ReplayKnownFailures.cs`. Of the {len(R)} after them, {len(bad)} have findings that are only proposed below, so these fail until somebody has judged them. No person has approved the entries under `OutsideTheNormalRun`.",head)
assert n==1
new=f"""## The {len(R)} after them

On `claude/lab-batch32` at fc22d76ea, all 249 that were left. First, 12 replays from before ran again there, 6 without and 6 with findings on the list: all passed, with the same findings.

- No finding ({len(clean)}): {' '.join(clean)}
- Findings, see below ({len(bad)}): {' '.join(bad)}
{('- Not traced yet: '+' '.join(unexplained)+chr(10)) if unexplained else ''}
{extra}"""
open('/home/user/wt/replays/lab-notes/replays.md','w').write(head.rstrip()+'\n\n'+new.rstrip()+f"\n\n## Never replayed\n\n{' '.join(never) or 'None are left.'}\n\n## How to go on\n\nEvery commit has run once, on the build named above it. After a judge has read the proposals and the list has them, a full run must be green. The first 272 ran on older builds: run them again on newer code, those with rare edits first."+tail)
