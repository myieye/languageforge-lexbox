#!/bin/bash
# links-two-versions.sh <seeds a-b> <dir>  (old = #267 in wt/breaker-old, new = wt/linksreview; both built)
export LTV_SEEDS=$1 LTV_DIR=$2; rm -rf $2; mkdir -p $2
o(){ LTV_STEP=$1 LTV_DB=$2 LTV_IMPORT=$3 run /home/user/wt/breaker-old; }
n(){ LTV_STEP=$1 LTV_DB=$2 LTV_IMPORT=$3 runnew; }
runnew(){ /tmp/run/dn vstest /home/user/wt/mf-ltvbin/LcmCrdt.Tests.dll --TestCaseFilter:"FullyQualifiedName~LinksTwoVersions" > $LTV_DIR/$LTV_STEP.log 2>&1 || { echo "$LTV_STEP failed"; grep -A6 "Error Message" $LTV_DIR/$LTV_STEP.log | head -8; }; }
run(){ (cd $1/backend/FwLite; /tmp/run/dn test LcmCrdt.Tests --no-build --filter "FullyQualifiedName~LinksTwoVersions" > $LTV_DIR/$LTV_STEP.log 2>&1 || { echo "$LTV_STEP failed"; grep -A6 "Error Message" $LTV_DIR/$LTV_STEP.log | head -8; }); }
o base old
n new1 new base.json                 # a new app edits
o offline old                        # the old app edits meanwhile
o oldsync old new1.json              # the old one gets the new edits, edits, and its server syncs with FieldWorks
n new2 new oldsync.json              # back to the new app, which edits
o oldsync2 old new2.json
n final new oldsync2.json
n finalfresh fresh oldsync2.json     # a new device
cd $LTV_DIR; for s in */; do s=${s%/}; cp $s/old.sqlite $s/upgraded.sqlite; cp $s/old.sqlite-wal $s/upgraded.sqlite-wal 2>/dev/null; done
n finalupgraded upgraded ""          # the old app is updated
python3 - "$LTV_DIR" <<'P'
import os,sys
d=sys.argv[1]; bad=lost=extra=links=0
for s in sorted(os.listdir(d)):
    if not os.path.isdir(f'{d}/{s}'): continue
    r=lambda n:[l for l in open(f'{d}/{s}/{n}.dump').read().splitlines() if not l.startswith('did ')]
    a,b,c=r('final'),r('finalfresh'),r('finalupgraded')
    if not a==b==c: bad+=1; print('DIVERGED',s)
    owner={l.split()[1]:l.split()[3] for l in a if l.startswith('sense')}
    comp=lambda x:{l.split()[1] for l in x if l.startswith('component')}
    old=r('oldsync2'); o={k for k in comp(old) if owner.get(k.split('>')[1])!=k.split('>')[0]}; f=comp(a); links+=len(f)
    if len([l for l in a if l.startswith('component')])!=len(f): print('DOUBLE',s)
    if o-f: lost+=1; print('old app shows, new not',s,o-f)
    if f-o: extra+=1; print('new shows, old not',s,f-o)
print('seeds diverged',bad,'lost',lost,'extra',extra,'links',links)
P
