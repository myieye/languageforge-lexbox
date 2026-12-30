#!/bin/bash
# merge/undo by request, killed at a random moment; then the state of the two words
cd $(dirname $0); P=5760; U=http://localhost:$P/api/mini-lcm/Harmony/lab
id(){ curl -s "$U/entries?count=1000" | python3 -c "import json,sys;print(next((e['id'] for e in json.load(sys.stdin) if e['lexemeForm'].get('seh')=='$1'),''))"; }
S=$(id nkhuku); T=$(id mbuzi)
for i in $(seq ${1:-12}); do
  curl -s "$U/entries?count=1000" > before.json
  if [ -n "$(id nkhuku)" ]; then curl -s -XPOST "$U/lab/merge?source=$S&target=$T&combine=true" >/dev/null & act=merge; else curl -s -XPOST "$U/lab/undo-merge?source=$S" >/dev/null & act=undo; fi
  ms=$((300+RANDOM%${2:-400})); sleep $(python3 -c "print($ms/1000)"); ./down.sh B; ./up.sh B
  curl -s "$U/entries?count=1000" > after.json
  python3 - $act $ms <<'P'
import json,sys
b,a=[{e['lexemeForm'].get('seh'):e for e in json.load(open(f))} for f in('before.json','after.json')]
f=lambda d:{k:json.dumps(v,sort_keys=True) for k,v in d.items()}
fb,fa=f(b),f(a); ch=[k for k in {**fb,**fa} if fb.get(k)!=fa.get(k)]
print(sys.argv[1:], 'changed',ch, 'senses',[len(a[k]['senses']) for k in('nkhuku','mbuzi') if k in a], 'ex',[sum(len(s['exampleSentences']) for s in a[k]['senses']) for k in('nkhuku','mbuzi') if k in a])
P
done
