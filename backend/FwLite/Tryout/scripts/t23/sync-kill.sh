#!/bin/bash
cd $(dirname $0); S=$PWD/worlds/ui/srv/lab.sqlite
port(){ [ $1 = A ] && echo 5750 || echo 5760; }
sum(){ curl -s "http://localhost:$(port $1)/api/mini-lcm/Harmony/lab/entries?count=5000" | python3 -c "
import json,sys,hashlib
e=sorted(json.load(sys.stdin),key=lambda x:x['id']);print(len(e),hashlib.md5(json.dumps(e,sort_keys=True).encode()).hexdigest()[:8])"; }
curl -s "http://localhost:5750/api/mini-lcm/Harmony/lab/entries?count=1" >/dev/null
for r in $(seq ${1:-6}); do
 for n in $(seq 25); do id=$(cat /proc/sys/kernel/random/uuid); s=$(cat /proc/sys/kernel/random/uuid)
  curl -s -XPOST http://localhost:5750/api/test/lab/add-new-entry -H content-type:application/json -d '{"id":"'$id'","lexemeForm":{"seh":"mawu'$r-$n'"},"citationForm":{},"literalMeaning":{},"note":{},"morphType":"Stem","senses":[{"id":"'$s'","entryId":"'$id'","gloss":{"en":"word '$r-$n'"},"definition":{},"semanticDomains":[],"exampleSentences":[],"pictures":[]}],"components":[],"complexForms":[],"complexFormTypes":[],"variantOf":[],"variants":[],"publishIn":[]}' | head -c 200 & [ $((n%5)) = 0 ] && wait
 done; wait
 for d in A B; do ms=$((RANDOM%2500)); (curl -s -m 60 -XPOST "http://localhost:$(port $d)/api/test/lab/lab-exchange?db=$S" | head -c 200; echo) & sleep $(python3 -c "print($ms/1000)"); ./down.sh $d; ./up.sh $d; echo "$r $d killed at $ms: $(sum $d)"; done
done
for d in A B A; do curl -s -XPOST "http://localhost:$(port $d)/api/test/lab/lab-exchange?db=$S"; echo; done
sum A; sum B
