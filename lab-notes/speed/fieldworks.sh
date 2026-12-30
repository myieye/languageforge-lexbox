cd $SPEED; L=../lock.sh
cp -r base base-devfw; $L ./run.sh dev $PWD/base-devfw fwsync; rm -f base-devfw/*-wal base-devfw/*-shm
for r in 1 2 3; do for b in dev ours; do src=base-${b}fw; w=w-fw3-$b; rm -rf $w; cp -r $src $w; $L ./run.sh $b $PWD/$w fwsync fwedits fwsync | sed -u "s/^{/{\"round\":$r,/" >> out/fw3-$b.jsonl; rm -rf $w; done; done
