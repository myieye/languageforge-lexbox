cd $SPEED; L=../lock.sh
while pgrep -f queue3.sh >/dev/null; do sleep 3; done
mkdir -p base-rev; cp base-extra/crdt.sqlite base-extra/remote* base-rev/
$L ./run.sh ours $PWD/base-rev reviewall; rm -f base-rev/*-wal base-rev/*-shm
ONLY=review N=5 BUILDS=ours OURSBASE=base-rev ./abab.sh 1 rev read edit
for b in base base-ours; do mkdir -p $b-an; cp $b/crdt.sqlite $b/remote* $b-an/; python3 - $b-an/crdt.sqlite <<'P'
import sqlite3,sys
c=sqlite3.connect(sys.argv[1]); c.execute('pragma analysis_limit=2000')
for t in 'Entry Sense ExampleSentence ComplexFormComponents Snapshots Commits ChangeEntities CommentThread UserComment SemanticDomain'.split(): c.execute(f'analyze "{t}"')
c.commit()
P
done
sed 's/src=base; /src=base-an; /; s/base-ours}/base-ours-an}/' abab.sh > abab-an.sh; chmod +x abab-an.sh
N=5 ./abab-an.sh 1 an read edit
