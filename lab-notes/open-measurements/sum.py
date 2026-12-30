import json,sys,statistics as st,glob
def med(v): return round(st.median(v)) if v else None
print(f"{'run':34} n | health home homeTask | cold words srv task calls | open srv task | warm words srv task rxK calls | open task")
for f in sys.argv[1:]:
    R=[json.loads(l) for l in open(f)]
    if not R: continue
    g=lambda fn: med([fn(r) for r in R])
    print(f"{f.split('/')[-1][:-6]:34} {len(R)} | {g(lambda r:r['health']):5} {g(lambda r:r['home']):5} {g(lambda r:r['homeCost']['task']):5} | "+' | '.join([
     f"{g(lambda r:r['cold']['words']):5} {g(lambda r:r['cold']['wordsCost']['srv']):5} {g(lambda r:r['cold']['wordsCost']['task']):5} {g(lambda r:r['cold']['callsBeforeWords']):3}/{g(lambda r:r['cold']['nCalls'])}",
     f"{g(lambda r:r['cold']['open']):5} {g(lambda r:r['cold']['openCost']['srv']):5} {g(lambda r:r['cold']['openCost']['task']):5}",
     f"{g(lambda r:r['warm']['words']):5} {g(lambda r:r['warm']['wordsCost']['srv']):5} {g(lambda r:r['warm']['wordsCost']['task']):5} {g(lambda r:r['warm']['settled']['rx'])>>10:5} {g(lambda r:r['warm']['callsBeforeWords']):3}/{g(lambda r:r['warm']['nCalls'])} settled {g(lambda r:r['warm']['settled']['srv']):5} {g(lambda r:r['warm']['settled']['task']):5}",
     f"{g(lambda r:r['warm']['open']):5} {g(lambda r:r['warm']['openCost']['task']):5}"]))
